using MediatR;
using SmartParking.Session.Application.Common.Images;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Contracts.Auditing;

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
    private readonly IUnitOfWork? _unitOfWork;
    private readonly IVehicleGrpcGateway? _vehicleGateway;
    private readonly ISessionPaymentGateway? _paymentGateway;
    private readonly IAuditTrail? _auditTrail;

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
    /// <param name="unitOfWork">Unit of work for auto-creating guest parking sessions (US-5.5).</param>
    /// <param name="vehicleGateway">Vehicle gateway to check registered owners.</param>
    /// <param name="paymentGateway">Read-only Auto-pay eligibility lookup for the exit fee preview.</param>
    /// <param name="auditTrail">Audit trail that records every entry gate decision.</param>
    public RecognizeVehicleCommandHandler(
        IVisionPlateRecognizer visionRecognizer,
        IParkingSessionRepository sessionRepository,
        IParkingLotGrpcGateway parkingLotGateway,
        ISessionImageStorage imageStorage,
        IPrepaidBookingLookup? prepaidBookings = null,
        IBarrierGateway? barrierGateway = null,
        INotificationSender? notifications = null,
        IUnitOfWork? unitOfWork = null,
        IVehicleGrpcGateway? vehicleGateway = null,
        ISessionPaymentGateway? paymentGateway = null,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _unitOfWork = unitOfWork;
        _vehicleGateway = vehicleGateway;
        _paymentGateway = paymentGateway;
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

            SlotAvailabilityResult? slotAvailability = null;
            if (existingSession == null && string.IsNullOrWhiteSpace(suggestedSlot))
            {
                slotAvailability = await _parkingLotGateway.CheckSlotAvailabilityAsync(
                    request.ParkingLotId,
                    preferredSlotCode: null,
                    cancellationToken);

                suggestedSlot = slotAvailability?.IsAvailable == true && !string.IsNullOrWhiteSpace(slotAvailability.SlotCode)
                    ? slotAvailability.SlotCode
                    : string.Empty;
            }

            var assignedSlot = suggestedSlot;

            string? bookingMessage = null;
            string? bookingWarningCode = null;
            var isTooEarlyBooking = false;
            PrepaidBookingInfo? earlyBooking = null;
            string? earlyTicketType = null;
            if (matchingBooking == null && existingSession == null && !string.IsNullOrWhiteSpace(detectedPlate) &&
                request.ParkingLotId is { } explainLotId && explainLotId != Guid.Empty && _prepaidBookings != null)
            {
                var explanation = await _prepaidBookings.ExplainNoBookingSafeAsync(detectedPlate, explainLotId, nowUtc, cancellationToken);
                bookingMessage = string.IsNullOrWhiteSpace(explanation?.Message) ? null : explanation.Message;
                isTooEarlyBooking = PrepaidBookingLookupExtensions.IsTooEarlyReason(explanation?.Reason, explanation?.Message);
                bookingWarningCode = isTooEarlyBooking ? "TOO_EARLY" : null;
                if (isTooEarlyBooking)
                {
                    earlyBooking = explanation?.ToEarlyBookingInfo();
                    earlyTicketType = explanation.ResolveEarlyTicketType();
                    if (!string.IsNullOrWhiteSpace(explanation?.SlotCode))
                    {
                        assignedSlot = explanation.SlotCode;
                        suggestedSlot = explanation.SlotCode;
                    }
                }
            }

            var isSlotAvailableForVehicle = matchingBooking != null || isTooEarlyBooking || (slotAvailability?.IsAvailable == true);
            string? lotFullMessage = null;
            if (!isSlotAvailableForVehicle && existingSession == null)
            {
                lotFullMessage = "Bãi đỗ xe đã đầy, không còn chỗ trống cho khách vãng lai.";
            }

            var barrierDecision = !visionResult.Success || string.IsNullOrWhiteSpace(detectedPlate) || isTooEarlyBooking
                ? new EntryBarrierDecision(false, BarrierTriggerReason.None)
                : EntryBarrierDecision.Evaluate(
                    visionResult.ConfidencePercent,
                    matchingBooking != null,
                    existingSession != null,
                    isSlotAvailableForVehicle,
                    visionResult.AutoAccepted);

            bool? barrierOpened = null;
            string? barrierMessage = null;
            string? barrierTrigger = null;
            ParkingSession? createdSession = null;

            if (barrierDecision.ShouldOpen)
            {
                var targetLotId = request.ParkingLotId ?? Guid.Empty;
                var barrierResult = await TryOpenEntryBarrierAsync(
                    targetLotId,
                    detectedPlate,
                    barrierDecision.Reason,
                    matchingBooking?.ReservationCode,
                    cancellationToken);

                barrierOpened = barrierResult.Opened;
                barrierMessage = barrierResult.Message;
                barrierTrigger = barrierDecision.Reason.ToString();

                // US-5.5: Automatically create a parking session for walk-in / guest vehicles (Khách vãng lai)
                if (barrierResult.Opened &&
                    matchingBooking == null &&
                    existingSession == null &&
                    _unitOfWork != null &&
                    targetLotId != Guid.Empty &&
                    !string.IsNullOrWhiteSpace(assignedSlot))
                {
                    var sessionId = Guid.NewGuid();
                    var occupyResult = await _parkingLotGateway.OccupySlotAsync(
                        targetLotId,
                        assignedSlot,
                        detectedPlate,
                        sessionId,
                        cancellationToken);

                    if (occupyResult.Success)
                    {
                        try
                        {
                            var fullContentType = SessionImageFormat.Detect(request.ImageBytes)
                                ?? (string.IsNullOrWhiteSpace(request.ContentType) ? "image/jpeg" : request.ContentType);
                            var entryFullPath = string.Empty;
                            if (request.ImageBytes is { Length: > 0 })
                            {
                                entryFullPath = await _imageStorage.UploadAsync(
                                    sessionId,
                                    "entry-full",
                                    request.ImageBytes,
                                    fullContentType,
                                    cancellationToken);
                            }

                            string? entryPlatePath = null;
                            var croppedBytes = SessionImageFormat.TryDecodeDataUrl(visionResult.CroppedImageBase64DataUrl, out var croppedMime);
                            if (croppedBytes is { Length: > 0 })
                            {
                                var detectedCroppedType = SessionImageFormat.Detect(croppedBytes) ?? croppedMime;
                                entryPlatePath = await _imageStorage.UploadAsync(
                                    sessionId,
                                    "entry-plate",
                                    croppedBytes,
                                    detectedCroppedType,
                                    cancellationToken);
                            }
                            else
                            {
                                entryPlatePath = entryFullPath;
                            }

                            RegisteredVehicleInfo? registeredVehicle = null;
                            if (_vehicleGateway != null)
                            {
                                registeredVehicle = await _vehicleGateway.GetVehicleByPlateAsync(detectedPlate, cancellationToken);
                            }

                            var session = ParkingSession.CreateCheckIn(
                                id: sessionId,
                                parkingLotId: targetLotId,
                                slotId: occupyResult.SlotId,
                                slotCode: occupyResult.SlotCode,
                                entryLicensePlate: detectedPlate,
                                entryFullImagePath: entryFullPath,
                                entryCroppedPlatePath: entryPlatePath,
                                entryConfidence: visionResult.ConfidencePercent,
                                entryAutoAccepted: true,
                                pricing: occupyResult.Pricing,
                                vehicleType: "Car",
                                bodyType: visionResult.BodyType,
                                registeredVehicleId: registeredVehicle?.VehicleId,
                                ownerUserId: registeredVehicle?.OwnerUserId,
                                checkInStaffId: request.StaffUserId,
                                checkInStaffName: request.StaffUserId.HasValue ? "Staff" : "Tự động (Auto LPR)",
                                entryTimeUtc: nowUtc,
                                reservationId: null);

                            await _sessionRepository.AddAsync(session, cancellationToken);
                            await _unitOfWork.SaveChangesAsync(cancellationToken);

                            createdSession = session;
                            assignedSlot = session.SlotCode;
                            barrierMessage = $"Đã mở barrier & tạo phiên đỗ xe vãng lai tự động (Ô {session.SlotCode})";

                            if (request.StaffUserId is { } staffUserId && staffUserId != Guid.Empty && _notifications != null)
                            {
                                await _notifications.SendAsync(
                                    SessionNotifications.GuestSessionAutoCreated(staffUserId, session),
                                    cancellationToken);
                            }

                            if (session.OwnerUserId is { } ownerId && _notifications != null)
                            {
                                var ownerNotice = SessionNotifications.CheckedIn(session);
                                if (ownerNotice != null)
                                {
                                    await _notifications.SendAsync(ownerNotice, cancellationToken);
                                }
                            }
                        }
                        catch (Exception)
                        {
                            await _parkingLotGateway.ReleaseSlotAsync(
                                occupyResult.SlotId,
                                occupyResult.SlotCode,
                                targetLotId,
                                sessionId,
                                CancellationToken.None);
                        }
                    }
                }
                else if (barrierResult.Opened &&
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
            else if (isTooEarlyBooking)
            {
                barrierOpened = false;
                barrierMessage = "Xe chưa đến giờ booking – cần nhân viên xác nhận.";
            }

            await RecordEntryGateAsync(
                request,
                detectedPlate,
                visionResult.ConfidencePercent,
                barrierDecision,
                barrierOpened,
                barrierMessage,
                matchingBooking?.ReservationCode,
                createdSession?.Id,
                isTooEarlyBooking ? "Xe chưa đến giờ booking"
                    : existingSession != null ? "Xe đang ở trong bãi"
                    : lotFullMessage ?? "Độ tin cậy nhận diện thấp, cần nhân viên xác nhận",
                cancellationToken);

            var status = string.IsNullOrWhiteSpace(detectedPlate)
                ? "needs_review"
                : existingSession != null
                    ? "needs_review"
                    : !isSlotAvailableForVehicle || isTooEarlyBooking
                        ? "needs_review"
                        : visionResult.AutoAccepted || matchingBooking != null || createdSession != null
                            ? "valid"
                            : "needs_review";

            var errorMsg = isInOtherLot
                ? FormatOtherLotMessage(detectedPlate, activeLotName, existingSession!.SlotCode)
                : existingSession != null
                    ? $"Xe {detectedPlate} hiện đang ở trong bãi (Ô {existingSession.SlotCode})."
                    : string.IsNullOrWhiteSpace(detectedPlate)
                        ? (visionResult.Message ?? "Không nhận diện được biển số")
                        : lotFullMessage
                            ?? (!visionResult.AutoAccepted && matchingBooking == null
                                ? visionResult.Message
                                : null);

            return new RecognitionResponseDto(
                SessionId: isInOtherLot ? null : (createdSession?.Id ?? existingSession?.Id),
                LicensePlate: detectedPlate,
                EntryLicensePlate: null,
                Confidence: Math.Round(visionResult.ConfidencePercent, 1),
                CroppedPlateUrl: croppedDataUrl,
                EntryFullImageUrl: null,
                EntryCroppedPlateUrl: null,
                CheckInDate: nowDateStr,
                CheckInTime: nowTimeStr,
                AssignedSlot: isInOtherLot ? string.Empty : (createdSession?.SlotCode ?? existingSession?.SlotCode ?? suggestedSlot),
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
                ReservationId: matchingBooking?.ReservationId ?? earlyBooking?.ReservationId,
                TicketType: SessionTicketTypes.From(matchingBooking?.ReservationId, matchingBooking?.BookingType) ?? earlyTicketType,
                ActiveLotName: activeLotName,
                IsParkedInOtherLot: isInOtherLot ? true : null,
                Booking: matchingBooking != null
                    ? EntryBookingDto.From(matchingBooking)
                    : (earlyBooking != null ? EntryBookingDto.From(earlyBooking) : null),
                BookingMessage: bookingMessage,
                BookingWarningCode: bookingWarningCode);
        }

        // Mode = Check-out: Chỉ lấy phiên gửi xe đang hoạt động nếu THẬT SỰ TỒN TẠI khớp với biển số quét được
        var activeSession = !string.IsNullOrWhiteSpace(normalizedPlate)
            ? await _sessionRepository.GetActiveByNormalizedPlateAsync(normalizedPlate, request.ParkingLotId, cancellationToken)
            : null;

        if (activeSession != null)
        {
            var (entryDateStr, entryTimeStr) = ParkingSessionDto.FormatVietnamDateTime(activeSession.EntryTimeUtc);
            var lookupResult = await _prepaidBookings.LookupForSessionSafeAsync(activeSession, cancellationToken, untilUtc: nowUtc);
            var prepaid = lookupResult.Status == PrepaidLookupStatus.Found ? lookupResult.Booking : null;
            // A booking made before time-segmented peak pricing keeps the old rule, as check-out will bill it
            var pricing = PrepaidBookingInfo.PricingFor(prepaid, activeSession.GetPricingSnapshot());
            // Whole-stay fee; its peak surcharge and lines are reported before any prepaid booking or pass is deducted
            var stayFee = SessionFeeCalculator.CalculateDetailed(activeSession.EntryTimeUtc, nowUtc, pricing);
            var formattedDuration = stayFee.FormattedDuration;
            var feePendingReconciliation = lookupResult.Status == PrepaidLookupStatus.ServiceUnavailable && stayFee.FeeVnd > 0;
            long? estimatedFeeVnd = feePendingReconciliation
                ? null
                : (prepaid is { IsMonthly: true }
                    ? MonthlyPassFee.Owed(activeSession.EntryTimeUtc, nowUtc, prepaid, pricing)
                    : PrepaidBookingFee.Remaining(stayFee.FeeVnd, prepaid, activeSession.EntryTimeUtc, nowUtc));
            var reservationId = activeSession.ReservationId ?? prepaid?.ReservationId;
            var autoPayEligible = estimatedFeeVnd is > 0 && _paymentGateway != null
                && await _paymentGateway.CanAutoPayEstimateAsync(activeSession, estimatedFeeVnd.Value, cancellationToken);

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
                TicketType: SessionTicketTypes.From(reservationId, prepaid?.BookingType),
                FeePendingReconciliation: feePendingReconciliation ? true : null,
                PeakSurchargeVnd: feePendingReconciliation ? null : stayFee.PeakSurchargeVnd,
                PeakLines: feePendingReconciliation ? null : PeakLineDto.FromAll(stayFee.PeakLines),
                AutoPayEligible: autoPayEligible ? true : null);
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

    /// <summary>
    /// Writes one audit row per recognised entry vehicle: whether the barrier opened, failed to open, or was held.
    /// Uses a separate save because the barrier has already acted and no session save may follow.
    /// </summary>
    /// <param name="request">Recognition command carrying the lot.</param>
    /// <param name="detectedPlate">Plate read by the camera; masked before it is stored.</param>
    /// <param name="confidencePercent">Recognition confidence in percent.</param>
    /// <param name="decision">Entry rule outcome that decided open or hold.</param>
    /// <param name="opened">Whether the barrier confirmed opening; null when it was not asked to open.</param>
    /// <param name="message">Operator-facing result message.</param>
    /// <param name="reservationCode">Matched booking code, if any.</param>
    /// <param name="createdSessionId">Session created for this entry, if any.</param>
    /// <param name="holdReason">Reason recorded when the barrier is held.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task RecordEntryGateAsync(
        RecognizeVehicleCommand request,
        string? detectedPlate,
        double confidencePercent,
        EntryBarrierDecision decision,
        bool? opened,
        string? message,
        string? reservationCode,
        Guid? createdSessionId,
        string holdReason,
        CancellationToken cancellationToken)
    {
        // Frames without a readable plate are camera noise, not vehicles at the gate.
        if (_auditTrail == null || string.IsNullOrWhiteSpace(detectedPlate))
            return;

        var details = new
        {
            plate = PiiMask.Plate(detectedPlate),
            confidence = Math.Round(confidencePercent, 1),
            trigger = decision.Reason.ToString(),
            reservationCode,
            sessionId = createdSessionId,
            message
        };

        var entry = decision.ShouldOpen
            ? new AuditEntry(AuditModules.Session, AuditActions.GateEntryOpen, "EntryGate", (request.ParkingLotId ?? Guid.Empty).ToString())
            {
                LotId = request.ParkingLotId,
                Reason = decision.Reason.ToString(),
                After = details,
                Outcome = opened == true ? AuditOutcome.Success : AuditOutcome.Failed,
                ErrorCode = opened == true ? null : "BARRIER_NOT_OPENED"
            }
            : new AuditEntry(AuditModules.Session, AuditActions.GateEntryHold, "EntryGate", (request.ParkingLotId ?? Guid.Empty).ToString())
            {
                LotId = request.ParkingLotId,
                Reason = holdReason,
                After = details,
                Outcome = AuditOutcome.Denied
            };

        await _auditTrail.WriteNowAsync(entry, cancellationToken);
    }

    /// <summary>
    /// Invokes the configured entry barrier gateway and fails safe to manual operation when no gateway
    /// is configured or the barrier controller cannot be reached.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot identifier.</param>
    /// <param name="licensePlate">Formatted vehicle license plate.</param>
    /// <param name="reason">Rule that triggered automatic entry opening.</param>
    /// <param name="reservationCode">Matched booking code, if any.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="BarrierOpenResult"/> reflecting device confirmation or manual operation fallback.</returns>
    private async Task<BarrierOpenResult> TryOpenEntryBarrierAsync(
        Guid parkingLotId,
        string licensePlate,
        BarrierTriggerReason reason,
        string? reservationCode,
        CancellationToken cancellationToken)
    {
        if (_barrierGateway == null)
        {
            return new BarrierOpenResult(false, "Vận hành thủ công – nhân viên xác nhận mở cổng");
        }

        try
        {
            return await _barrierGateway.OpenEntryBarrierAsync(
                new BarrierOpenCommand(parkingLotId, licensePlate, reason, reservationCode),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return new BarrierOpenResult(false, "Không kết nối được barrier – vui lòng vận hành thủ công");
        }
    }
}
