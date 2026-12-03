using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Images;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;

/// <summary>
/// Handler for <see cref="ConfirmCheckInCommand"/> creating an active parking session.
/// </summary>
public class ConfirmCheckInCommandHandler : IRequestHandler<ConfirmCheckInCommand, ParkingSessionDto>
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISessionImageStorage _imageStorage;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;
    private readonly IVehicleGrpcGateway _vehicleGateway;
    private readonly INotificationSender _notifications;
    private readonly ILogger<ConfirmCheckInCommandHandler> _logger;
    private readonly IPrepaidBookingLookup? _prepaidBookings;
    private readonly IAuditTrail? _auditTrail;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="sessionRepository">Sessions.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="imageStorage">Image storage.</param>
    /// <param name="parkingLotGateway">Parking gRPC gateway.</param>
    /// <param name="vehicleGateway">Vehicle gRPC gateway.</param>
    /// <param name="notifications">Best-effort notification sender, called after commit.</param>
    /// <param name="logger">Audit and compensation log.</param>
    /// <param name="prepaidBookings">Optional Booking lookup used to link the session to its booking.</param>
    public ConfirmCheckInCommandHandler(
        IParkingSessionRepository sessionRepository,
        IUnitOfWork unitOfWork,
        ISessionImageStorage imageStorage,
        IParkingLotGrpcGateway parkingLotGateway,
        IVehicleGrpcGateway vehicleGateway,
        INotificationSender notifications,
        ILogger<ConfirmCheckInCommandHandler> logger,
        IPrepaidBookingLookup? prepaidBookings = null,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _prepaidBookings = prepaidBookings;
        _logger = logger;
        _notifications = notifications;
        _sessionRepository = sessionRepository;
        _unitOfWork = unitOfWork;
        _imageStorage = imageStorage;
        _parkingLotGateway = parkingLotGateway;
        _vehicleGateway = vehicleGateway;
    }

    /// <summary>
    /// Opens a session, occupies the slot and notifies the registered owner after commit.
    /// Images are checked before the slot is taken, and the slot is released again if anything fails before the session is saved.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resulting DTO.</returns>
    /// <exception cref="BadRequestException">Invalid plate, slot refused by Parking, or an image that is not JPEG/PNG (400).</exception>
    /// <exception cref="ConflictException">The vehicle already has an active session (400, CONFLICT).</exception>
    public async Task<ParkingSessionDto> Handle(ConfirmCheckInCommand request, CancellationToken cancellationToken)
    {
        var normalizedPlate = LicensePlateNormalizer.Normalize(request.LicensePlate);
        if (string.IsNullOrWhiteSpace(normalizedPlate))
        {
            throw new BadRequestException("Biển số xe vào không hợp lệ.");
        }

        // BR-SPOT-05: A vehicle can have only one open parking session at a time
        var existingSession = await _sessionRepository.GetActiveByNormalizedPlateAsync(
            normalizedPlate,
            parkingLotId: null,
            cancellationToken);

        if (existingSession != null)
        {
            var slotLabel = string.IsNullOrWhiteSpace(existingSession.SlotCode)
                ? "chưa gán ô - bị phạt"
                : $"Ô {existingSession.SlotCode}";

            if (request.ParkingLotId is { } targetLotId &&
                targetLotId != Guid.Empty &&
                existingSession.ParkingLotId != targetLotId)
            {
                var otherLotName = await _parkingLotGateway.GetParkingLotNameAsync(
                    existingSession.ParkingLotId,
                    cancellationToken);

                var otherLotMessage = !string.IsNullOrWhiteSpace(otherLotName)
                    ? $"Xe {existingSession.EntryLicensePlate} hiện đang đỗ ở bãi khác: {otherLotName} ({slotLabel})."
                    : $"Xe {existingSession.EntryLicensePlate} hiện đang đỗ ở bãi khác ({slotLabel}).";

                throw new ConflictException(otherLotMessage);
            }

            var sameLotSlotText = string.IsNullOrWhiteSpace(existingSession.SlotCode)
                ? "(chưa gán ô - bị phạt)"
                : $"tại ô {existingSession.SlotCode}";
            throw new ConflictException(
                $"Xe mang biển số {existingSession.EntryLicensePlate} đang có phiên gửi xe hoạt động {sameLotSlotText}.");
        }

        if (request.ParkingLotId is { } lotId &&
            await _sessionRepository.HasActiveSessionOnSlotAsync(lotId, request.AssignedSlot, cancellationToken))
        {
            throw new SlotOccupiedException();
        }

        // The stored content type comes from the bytes, never from the client, so a disguised file cannot be served as HTML.
        string? fullImageContentType = null;
        if (request.FullImageBytes is { Length: > 0 })
        {
            fullImageContentType = SessionImageFormat.RequireSupported(request.FullImageBytes);
        }

        var croppedBytes = TryDecodeDataUrl(request.CroppedPlateDataUrl, out _);
        string? croppedContentType = null;
        if (croppedBytes is { Length: > 0 })
        {
            croppedContentType = SessionImageFormat.RequireSupported(croppedBytes);
        }

        var sessionId = Guid.NewGuid();
        var formattedPlate = LicensePlateNormalizer.FormatDisplay(request.LicensePlate);

        // 1. Occupy slot in Parking Service via gRPC (also triggers SignalR broadcast to 3D/2D map)
        var occupyResult = await _parkingLotGateway.OccupySlotAsync(
            request.ParkingLotId,
            request.AssignedSlot,
            formattedPlate,
            sessionId,
            cancellationToken);

        if (!occupyResult.Success)
        {
            throw new BadRequestException(
                string.IsNullOrWhiteSpace(occupyResult.Message)
                    ? $"Không thể xếp xe vào ô {request.AssignedSlot}."
                    : occupyResult.Message);
        }

        ParkingSession session;
        PrepaidBookingInfo? booking = null;
        try
        {
            if (await _sessionRepository.HasActiveSessionOnSlotAsync(occupyResult.ParkingLotId, occupyResult.SlotCode, cancellationToken))
            {
                throw new SlotOccupiedException();
            }

            // Run independent lookups and uploads together after the slot has been secured.
            var vehicleTask = _vehicleGateway.GetVehicleByPlateAsync(formattedPlate, cancellationToken);
            var fullImageTask = fullImageContentType != null
                ? _imageStorage.UploadAsync(sessionId, "entry-full", request.FullImageBytes!, fullImageContentType, cancellationToken)
                : Task.FromResult(string.Empty);
            var plateImageTask = croppedContentType != null
                ? _imageStorage.UploadAsync(sessionId, "entry-plate", croppedBytes!, croppedContentType, cancellationToken)
                : Task.FromResult(string.Empty);
            var bookingTask = ResolveBookingAsync(formattedPlate, occupyResult.ParkingLotId, sessionId, cancellationToken);

            await Task.WhenAll(vehicleTask, fullImageTask, plateImageTask, bookingTask);

            var registeredVehicle = await vehicleTask;
            var entryFullPath = await fullImageTask;
            var entryPlatePath = croppedContentType != null
                ? await plateImageTask
                : string.IsNullOrWhiteSpace(entryFullPath) ? null : entryFullPath;
            booking = await bookingTask;

            // 4. Create & persist ParkingSession in SmartParking_Session DB
            session = ParkingSession.CreateCheckIn(
                id: sessionId,
                parkingLotId: occupyResult.ParkingLotId,
                slotId: occupyResult.SlotId,
                slotCode: occupyResult.SlotCode,
                entryLicensePlate: formattedPlate,
                entryFullImagePath: entryFullPath,
                entryCroppedPlatePath: entryPlatePath,
                entryConfidence: request.Confidence,
                entryAutoAccepted: request.AutoAccepted,
                pricing: occupyResult.Pricing,
                vehicleType: "Car",
                bodyType: request.BodyType,
                registeredVehicleId: registeredVehicle?.VehicleId,
                ownerUserId: registeredVehicle?.OwnerUserId,
                checkInStaffId: request.StaffUserId,
                checkInStaffName: request.StaffName,
                reservationId: booking?.ReservationId,
                bookedEndTimeUtc: booking?.EndTimeUtc);

            await _sessionRepository.AddAsync(session, cancellationToken);
            // Same save as the session: a confirmed check-in is the staff letting the vehicle through the entry gate.
            _auditTrail?.Record(new AuditEntry(AuditModules.Session, AuditActions.GateEntryManual, "EntryGate", occupyResult.ParkingLotId.ToString())
            {
                LotId = occupyResult.ParkingLotId,
                Reason = request.AutoAccepted ? "AutoAccepted" : "StaffConfirmed",
                After = new
                {
                    sessionId,
                    plate = formattedPlate,
                    slotCode = occupyResult.SlotCode,
                    confidence = Math.Round(request.Confidence, 1),
                    reservationId = booking?.ReservationId
                }
            });
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (SlotOccupiedException)
        {
            // The unique-index winner owns this slot; releasing it would undo another check-in.
            throw;
        }
        catch
        {
            // The slot is already Occupied in Parking; without a saved session nothing would ever free it.
            await ReleaseOccupiedSlotAsync(occupyResult, sessionId);
            throw;
        }

        if (booking?.SlotId is { } bookedSlotId && bookedSlotId != session.SlotId)
        {
            try
            {
                // The session is committed; request cancellation must not strand the old hold.
                if (!await _parkingLotGateway.ReleaseSlotHoldAsync(bookedSlotId, booking.ReservationId, formattedPlate, CancellationToken.None))
                {
                    _logger.LogWarning("Booking hold release refused. ReservationId={ReservationId} SlotId={SlotId}", booking.ReservationId, bookedSlotId);
                }
            }
            catch (Exception ex)
            {
                // Booking's hold worker retries while the session is active.
                _logger.LogWarning(ex, "Booking hold release failed. ReservationId={ReservationId} SlotId={SlotId}", booking.ReservationId, bookedSlotId);
            }
        }

        if (SessionNotifications.CheckedIn(session) is { } notification)
        {
            await _notifications.SendAsync(notification, cancellationToken);
        }

        return ParkingSessionDto.From(session);
    }

    /// <summary>
    /// Finds the active booking of the plate unless another session already used it. A monthly pass is not linked:
    /// it covers every stay while in force and check-out finds it by plate.
    /// </summary>
    /// <param name="plate">Formatted entry plate.</param>
    /// <param name="parkingLotId">Lot of the check-in.</param>
    /// <param name="sessionId">Session being opened, for the log.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The booking to link, or null for a walk-in session.</returns>
    private async Task<PrepaidBookingInfo?> ResolveBookingAsync(string plate, Guid parkingLotId, Guid sessionId, CancellationToken cancellationToken)
    {
        if (_prepaidBookings == null)
        {
            return null;
        }

        var nowUtc = DateTime.UtcNow;
        var booking = await _prepaidBookings.FindAsync(plate, parkingLotId, nowUtc, cancellationToken);
        if (booking == null)
        {
            var explanation = await _prepaidBookings.ExplainNoBookingDetailAsync(plate, parkingLotId, nowUtc, cancellationToken);
            if (PrepaidBookingLookupExtensions.IsTooEarlyReason(explanation?.Reason, explanation?.Message))
            {
                booking = explanation?.ToEarlyBookingInfo();
            }
        }
        if (booking == null)
        {
            return null;
        }

        if (booking.IsMonthly)
        {
            // A monthly pass covers every stay until it ends, so stays are not linked to it (one booking opens one
            // linked session); check-out finds the pass by plate and entry time. Its slot stays held for the month.
            _logger.LogInformation(
                "Monthly pass holder checked in; stay not linked to the pass. ReservationId={ReservationId} SessionId={SessionId}",
                booking.ReservationId, sessionId);
            return null;
        }

        if (await _sessionRepository.ExistsByReservationIdAsync(booking.ReservationId, cancellationToken))
        {
            _logger.LogWarning(
                "Booking already used by another session; checking in as walk-in. ReservationId={ReservationId} SessionId={SessionId}",
                booking.ReservationId, sessionId);
            return null;
        }

        return booking;
    }

    /// <summary>
    /// Best-effort compensation: frees a slot occupied for a check-in that could not be saved. Never throws,
    /// so the caller can rethrow the original error.
    /// </summary>
    /// <param name="occupyResult">The slot that was occupied.</param>
    /// <param name="sessionId">The session ID sent to Parking when occupying.</param>
    /// <returns>A task that completes when the release was attempted.</returns>
    private async Task ReleaseOccupiedSlotAsync(OccupySlotResult occupyResult, Guid sessionId)
    {
        try
        {
            // CancellationToken.None: the request may already be cancelled, but the slot must still be freed.
            var released = await _parkingLotGateway.ReleaseSlotAsync(
                occupyResult.SlotId,
                occupyResult.SlotCode,
                occupyResult.ParkingLotId,
                sessionId,
                CancellationToken.None);

            if (released is { Success: false })
            {
                _logger.LogError(
                    "Check-in failed and slot release was refused. Slot={SlotCode} Lot={LotId} SessionId={SessionId} Message={Message}",
                    occupyResult.SlotCode, occupyResult.ParkingLotId, sessionId, released.Message);
            }
            else
            {
                _logger.LogWarning(
                    "Check-in failed after occupying the slot; slot released. Slot={SlotCode} Lot={LotId} SessionId={SessionId}",
                    occupyResult.SlotCode, occupyResult.ParkingLotId, sessionId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Check-in failed and slot release failed; slot must be freed by hand. Slot={SlotCode} Lot={LotId} SessionId={SessionId}",
                occupyResult.SlotCode, occupyResult.ParkingLotId, sessionId);
        }
    }

    /// <summary>
    /// Decodes a data URL or raw base64 string into bytes.
    /// </summary>
    /// <param name="dataUrlOrBase64">A "data:&lt;mime&gt;;base64,..." URL or plain base64.</param>
    /// <param name="contentType">The MIME type named in the data URL, or "image/jpeg". Not trusted for storage.</param>
    /// <returns>The bytes, or null when the input is empty or not valid base64.</returns>
    public static byte[]? TryDecodeDataUrl(string? dataUrlOrBase64, out string contentType) =>
        SessionImageFormat.TryDecodeDataUrl(dataUrlOrBase64, out contentType);
}
