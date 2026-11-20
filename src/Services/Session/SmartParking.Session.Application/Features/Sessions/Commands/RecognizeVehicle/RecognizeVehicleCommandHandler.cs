using MediatR;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;

/// <summary>
/// Handler for <see cref="RecognizeVehicleCommand"/> orchestrating plate recognition via vision and checking session state.
/// </summary>
public class RecognizeVehicleCommandHandler : IRequestHandler<RecognizeVehicleCommand, RecognitionResponseDto>
{
    private readonly IVisionPlateRecognizer _visionRecognizer;
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;
    private readonly ISessionImageStorage _imageStorage;
    private readonly IPrepaidBookingLookup? _prepaidBookings;
    private readonly IBarrierGateway? _barrierGateway;
    private readonly INotificationSender? _notifications;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecognizeVehicleCommandHandler"/> class.
    /// </summary>
    /// <param name="visionRecognizer">The plate recognition service.</param>
    /// <param name="sessionRepository">The session repository.</param>
    /// <param name="parkingLotGateway">The parking lot gRPC gateway.</param>
    /// <param name="imageStorage">The session image storage.</param>
    /// <param name="prepaidBookings">Booking lookup for entry plate matching and exit prepayment deduction.</param>
    /// <param name="barrierGateway">Gateway for sending open commands to the entry barrier.</param>
    /// <param name="notifications">Best-effort notification sender for staff alerts.</param>
    public RecognizeVehicleCommandHandler(
        IVisionPlateRecognizer visionRecognizer,
        IParkingSessionRepository sessionRepository,
        IParkingLotGrpcGateway parkingLotGateway,
        ISessionImageStorage imageStorage,
        IPrepaidBookingLookup? prepaidBookings = null,
        IBarrierGateway? barrierGateway = null,
        INotificationSender? notifications = null)
    {
        _prepaidBookings = prepaidBookings;
        _barrierGateway = barrierGateway;
        _notifications = notifications;
        _visionRecognizer = visionRecognizer;
        _sessionRepository = sessionRepository;
        _parkingLotGateway = parkingLotGateway;
        _imageStorage = imageStorage;
    }

    /// <summary>
    /// Handles the recognition command for check-in or check-out vehicle plate detection. At check-in the plate is
    /// matched with the lot's bookings and monthly passes (US-5.1): a match suggests the booked slot and is returned
    /// with its type and end; otherwise the staff gets the reason the plate cannot use a booking, if it has one.
    /// At check-out, returns the estimated fee after applying any matched booking or pass.
    /// </summary>
    /// <param name="request">The recognize vehicle command request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A recognition response containing plate detection results and session details.</returns>
    public async Task<RecognitionResponseDto> Handle(RecognizeVehicleCommand request, CancellationToken cancellationToken)
    {
        var visionResult = await _visionRecognizer.RecognizePlateAsync(
            request.ImageBytes,
            request.ContentType,
            cancellationToken);

        var nowUtc = DateTime.UtcNow;
        var (nowDateStr, nowTimeStr) = ParkingSessionDto.FormatVietnamDateTime(nowUtc);
        var fullImageDataUrl = $"data:{(string.IsNullOrWhiteSpace(request.ContentType) ? "image/jpeg" : request.ContentType)};base64,{Convert.ToBase64String(request.ImageBytes)}";
        var croppedDataUrl = !string.IsNullOrWhiteSpace(visionResult.CroppedImageBase64DataUrl)
            ? visionResult.CroppedImageBase64DataUrl!
            : fullImageDataUrl;

        var detectedPlate = LicensePlateNormalizer.FormatDisplay(visionResult.Plate);
        var normalizedPlate = LicensePlateNormalizer.Normalize(detectedPlate);
        var isCheckOut = string.Equals(request.Mode?.Trim(), "checkout", StringComparison.OrdinalIgnoreCase);

        if (!isCheckOut)
        {
            // Mode = Check-in
            // Check if vehicle already has an active session across all lots (BR-SPOT-05)
            var existingSession = !string.IsNullOrWhiteSpace(normalizedPlate)
                ? await _sessionRepository.GetActiveByNormalizedPlateAsync(normalizedPlate, parkingLotId: null, cancellationToken)
                : null;

            var isInOtherLot = existingSession != null
                && request.ParkingLotId.HasValue
                && request.ParkingLotId.Value != Guid.Empty
                && existingSession.ParkingLotId != request.ParkingLotId.Value;

            string? activeLotName = null;
            if (isInOtherLot)
            {
                activeLotName = await _parkingLotGateway.GetParkingLotNameAsync(
                    existingSession!.ParkingLotId,
                    cancellationToken);
            }

            // US-5.2: Compare scanned plate against active confirmed bookings in Booking Service.
            PrepaidBookingInfo? matchingBooking = null;
            if (!string.IsNullOrWhiteSpace(detectedPlate) &&
                existingSession == null &&
                request.ParkingLotId is { } lotId && lotId != Guid.Empty &&
                _prepaidBookings != null)
            {
                matchingBooking = await _prepaidBookings.FindAsync(detectedPlate, lotId, nowUtc, cancellationToken);
            }

            var suggestedSlot = matchingBooking != null && !string.IsNullOrWhiteSpace(matchingBooking.SlotCode)
                ? matchingBooking.SlotCode
                : string.Empty;

            if (existingSession == null && string.IsNullOrWhiteSpace(suggestedSlot))
            {
                var slotAvailability = await _parkingLotGateway.CheckSlotAvailabilityAsync(
                    request.ParkingLotId,
                    preferredSlotCode: null,
                    cancellationToken);

                suggestedSlot = slotAvailability.IsAvailable && !string.IsNullOrWhiteSpace(slotAvailability.SlotCode)
                    ? slotAvailability.SlotCode
                    : string.Empty;
            }

            string? bookingMessage = null;
            if (matchingBooking == null && existingSession == null && !string.IsNullOrWhiteSpace(detectedPlate) &&
                request.ParkingLotId is { } explainLotId && explainLotId != Guid.Empty && _prepaidBookings != null)
            {
                var reason = await _prepaidBookings.ExplainNoBookingAsync(detectedPlate, explainLotId, nowUtc, cancellationToken);
                bookingMessage = string.IsNullOrWhiteSpace(reason) ? null : reason;
            }

            var barrierDecision = EntryBarrierDecision.Evaluate(
                visionResult.ConfidencePercent,
                matchingBooking != null,
                existingSession != null);

            bool? barrierOpened = null;
            string? barrierMessage = null;
            string? barrierTrigger = null;

            if (barrierDecision.ShouldOpen)
            {
                var targetLotId = request.ParkingLotId ?? Guid.Empty;
                var barrierResult = _barrierGateway != null
                    ? await _barrierGateway.OpenEntryBarrierAsync(
                        new BarrierOpenCommand(targetLotId, detectedPlate, barrierDecision.Reason, matchingBooking?.ReservationCode),
                        cancellationToken)
                    : new BarrierOpenResult(true, "Đã mở barrier");

                barrierOpened = barrierResult.Opened;
                barrierMessage = barrierResult.Message;
                barrierTrigger = barrierDecision.Reason.ToString();

                if (barrierResult.Opened &&
                    request.StaffUserId is { } staffUserId && staffUserId != Guid.Empty &&
                    _notifications != null)
                {
                    await _notifications.SendAsync(
                        SessionNotifications.BarrierOpened(
                            staffUserId,
                            targetLotId,
                            normalizedPlate,
                            barrierDecision.Reason,
                            matchingBooking?.ReservationCode,
                            nowUtc),
                        cancellationToken);
                }
            }

            var status = string.IsNullOrWhiteSpace(detectedPlate)
                ? "needs_review"
                : existingSession != null
                    ? "needs_review"
                    : visionResult.AutoAccepted || matchingBooking != null
                        ? "valid"
                        : "needs_review";

            var errorMsg = isInOtherLot
                ? FormatOtherLotMessage(detectedPlate, activeLotName, existingSession!.SlotCode)
                : existingSession != null
                    ? $"Xe {detectedPlate} hiện đang ở trong bãi (Ô {existingSession.SlotCode})."
                    : string.IsNullOrWhiteSpace(detectedPlate)
                        ? (visionResult.Message ?? "Không nhận diện được biển số")
                        : !visionResult.AutoAccepted && matchingBooking == null
                            ? visionResult.Message
                            : null;

            return new RecognitionResponseDto(
                SessionId: isInOtherLot ? null : existingSession?.Id,
                LicensePlate: detectedPlate,
                EntryLicensePlate: null,
                Confidence: Math.Round(visionResult.ConfidencePercent, 1),
                CroppedPlateUrl: croppedDataUrl,
                EntryFullImageUrl: null,
                EntryCroppedPlateUrl: null,
                CheckInDate: nowDateStr,
                CheckInTime: nowTimeStr,
                AssignedSlot: isInOtherLot ? string.Empty : (existingSession?.SlotCode ?? suggestedSlot),
                CheckOutDate: null,
                CheckOutTime: null,
                TotalDuration: null,
                EstimatedFee: null,
                Status: status,
                ErrorMessage: errorMsg,
                BodyType: visionResult.BodyType,
                AutoAccepted: visionResult.AutoAccepted,
                CheckInTimeUtc: nowUtc,
                CheckOutTimeUtc: null,
                BarrierOpened: barrierOpened,
                BarrierMessage: barrierMessage,
                BarrierTrigger: barrierTrigger,
                ReservationId: matchingBooking?.ReservationId,
                TicketType: SessionTicketTypes.From(matchingBooking?.ReservationId, matchingBooking?.BookingType),
                ActiveLotName: activeLotName,
                IsParkedInOtherLot: isInOtherLot ? true : null,
                Booking: matchingBooking != null ? EntryBookingDto.From(matchingBooking) : null,
                BookingMessage: bookingMessage);
        }

        // Mode = Check-out: Chỉ lấy phiên gửi xe đang hoạt động nếu THẬT SỰ TỒN TẠI khớp với biển số quét được
        var activeSession = !string.IsNullOrWhiteSpace(normalizedPlate)
            ? await _sessionRepository.GetActiveByNormalizedPlateAsync(normalizedPlate, request.ParkingLotId, cancellationToken)
            : null;

        if (activeSession != null)
        {
            var (entryDateStr, entryTimeStr) = ParkingSessionDto.FormatVietnamDateTime(activeSession.EntryTimeUtc);
            var (_, estimatedFeeVnd, formattedDuration) = activeSession.EstimateFeeAt(nowUtc);
            var prepaid = await _prepaidBookings.FindMatchingAsync(activeSession, cancellationToken);
            estimatedFeeVnd = prepaid is { IsMonthly: true }
                ? MonthlyPassFee.Owed(activeSession.EntryTimeUtc, nowUtc, prepaid, activeSession.GetPricingSnapshot())
                : PrepaidBookingFee.Remaining(estimatedFeeVnd, prepaid, activeSession.EntryTimeUtc, nowUtc);
            var reservationId = activeSession.ReservationId ?? prepaid?.ReservationId;

            // Đọc ảnh xe vào & biển số vào đã lưu trong kho lưu trữ để trả về trực tiếp dưới dạng Data URL
            var storedEntryFull = !string.IsNullOrWhiteSpace(activeSession.EntryFullImagePath)
                ? await _imageStorage.DownloadAsync(activeSession.EntryFullImagePath, cancellationToken)
                : null;

            var storedEntryPlate = !string.IsNullOrWhiteSpace(activeSession.EntryCroppedPlatePath)
                ? await _imageStorage.DownloadAsync(activeSession.EntryCroppedPlatePath, cancellationToken)
                : storedEntryFull;

            var entryFullUrl = storedEntryFull != null
                ? $"data:{storedEntryFull.ContentType};base64,{Convert.ToBase64String(storedEntryFull.Bytes)}"
                : fullImageDataUrl;

            var entryPlateUrl = storedEntryPlate != null
                ? $"data:{storedEntryPlate.ContentType};base64,{Convert.ToBase64String(storedEntryPlate.Bytes)}"
                : croppedDataUrl;

            var status = visionResult.AutoAccepted ? "valid" : "needs_review";
            var errorMessage = !visionResult.AutoAccepted ? visionResult.Message : null;

            return new RecognitionResponseDto(
                SessionId: activeSession.Id,
                LicensePlate: detectedPlate,
                EntryLicensePlate: activeSession.EntryLicensePlate,
                Confidence: Math.Round(visionResult.ConfidencePercent, 1),
                CroppedPlateUrl: croppedDataUrl,
                EntryFullImageUrl: entryFullUrl,
                EntryCroppedPlateUrl: entryPlateUrl,
                CheckInDate: entryDateStr,
                CheckInTime: entryTimeStr,
                AssignedSlot: activeSession.SlotCode,
                CheckOutDate: nowDateStr,
                CheckOutTime: nowTimeStr,
                TotalDuration: formattedDuration,
                EstimatedFee: estimatedFeeVnd,
                Status: status,
                ErrorMessage: errorMessage,
                BodyType: visionResult.BodyType,
                AutoAccepted: visionResult.AutoAccepted,
                CheckInTimeUtc: activeSession.EntryTimeUtc,
                CheckOutTimeUtc: nowUtc,
                ReservationId: reservationId,
                TicketType: SessionTicketTypes.From(reservationId, prepaid?.BookingType));
        }

        // Không có phiên gửi xe ở bãi hiện tại -> kiểm tra xem xe có đang đỗ ở bãi khác không
        string? otherLotName = null;
        string? otherLotErrorMessage = null;
        var isCheckOutInOtherLot = false;
        if (!string.IsNullOrWhiteSpace(normalizedPlate)
            && request.ParkingLotId is { } checkoutLotId
            && checkoutLotId != Guid.Empty)
        {
            var otherLotSession = await _sessionRepository.GetActiveByNormalizedPlateAsync(
                normalizedPlate,
                parkingLotId: null,
                cancellationToken);

            if (otherLotSession != null && otherLotSession.ParkingLotId != checkoutLotId)
            {
                isCheckOutInOtherLot = true;
                otherLotName = await _parkingLotGateway.GetParkingLotNameAsync(
                    otherLotSession.ParkingLotId,
                    cancellationToken);
                otherLotErrorMessage = FormatOtherLotMessage(detectedPlate, otherLotName, otherLotSession.SlotCode);
            }
        }

        // Không có phiên gửi xe tương ứng trong DB -> Không trả về ảnh xe vào (EntryFullImageUrl = null, EntryCroppedPlateUrl = null)
        return new RecognitionResponseDto(
            SessionId: null,
            LicensePlate: detectedPlate,
            EntryLicensePlate: string.Empty,
            Confidence: Math.Round(visionResult.ConfidencePercent, 1),
            CroppedPlateUrl: croppedDataUrl,
            EntryFullImageUrl: null,
            EntryCroppedPlateUrl: null,
            CheckInDate: "--",
            CheckInTime: "--:--:--",
            AssignedSlot: "--",
            CheckOutDate: nowDateStr,
            CheckOutTime: nowTimeStr,
            TotalDuration: "--",
            EstimatedFee: 0,
            Status: "needs_review",
            ErrorMessage: otherLotErrorMessage
                ?? (string.IsNullOrWhiteSpace(detectedPlate)
                    ? "Không nhận diện được biển số xe ra – vui lòng nhập biển số để tra cứu xe vào."
                    : $"Không tìm thấy dữ liệu xe vào cho biển số {detectedPlate}."),
            BodyType: visionResult.BodyType,
            AutoAccepted: false,
            CheckInTimeUtc: null,
            CheckOutTimeUtc: nowUtc,
            ActiveLotName: otherLotName,
            IsParkedInOtherLot: isCheckOutInOtherLot ? true : null);
    }

    /// <summary>
    /// Formats a Vietnamese conflict message indicating which other parking lot and slot currently holds the vehicle.
    /// </summary>
    /// <param name="plate">Formatted vehicle license plate.</param>
    /// <param name="lotName">Display name of the other parking lot, if resolved.</param>
    /// <param name="slotCode">Occupied slot code in that other lot.</param>
    /// <returns>A user-facing Vietnamese message naming the lot when available.</returns>
    private static string FormatOtherLotMessage(string plate, string? lotName, string slotCode) =>
        !string.IsNullOrWhiteSpace(lotName)
            ? $"Xe {plate} hiện đang đỗ ở bãi khác: {lotName} (Ô {slotCode})."
            : $"Xe {plate} hiện đang đỗ ở bãi khác (Ô {slotCode}).";
}
