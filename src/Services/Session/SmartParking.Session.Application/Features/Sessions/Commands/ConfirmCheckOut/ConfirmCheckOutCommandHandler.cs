using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Images;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;

/// <summary>
/// Handler for <see cref="ConfirmCheckOutCommand"/> completing an active session and releasing the slot.
/// </summary>
public class ConfirmCheckOutCommandHandler : IRequestHandler<ConfirmCheckOutCommand, ParkingSessionDto>
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISessionImageStorage _imageStorage;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;
    private readonly INotificationSender _notifications;
    private readonly ILogger<ConfirmCheckOutCommandHandler> _logger;
    private readonly TimeProvider _time;
    private readonly IPrepaidBookingLookup? _prepaidBookings;
    private readonly IAuditTrail? _auditTrail;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="sessionRepository">Sessions.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="imageStorage">Image storage.</param>
    /// <param name="parkingLotGateway">Parking gRPC gateway.</param>
    /// <param name="notifications">Best-effort notification sender, called after commit.</param>
    /// <param name="logger">Audit and compensation log.</param>
    /// <param name="timeProvider">Clock for the exit time; defaults to the system clock.</param>
    /// <param name="prepaidBookings">Prepaid booking lookup.</param>
    /// <param name="auditTrail">Audit trail for fee overrides.</param>
    public ConfirmCheckOutCommandHandler(
        IParkingSessionRepository sessionRepository,
        IUnitOfWork unitOfWork,
        ISessionImageStorage imageStorage,
        IParkingLotGrpcGateway parkingLotGateway,
        INotificationSender notifications,
        ILogger<ConfirmCheckOutCommandHandler> logger,
        TimeProvider? timeProvider = null,
        IPrepaidBookingLookup? prepaidBookings = null,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _prepaidBookings = prepaidBookings;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
        _notifications = notifications;
        _sessionRepository = sessionRepository;
        _unitOfWork = unitOfWork;
        _imageStorage = imageStorage;
        _parkingLotGateway = parkingLotGateway;
    }

    /// <summary>
    /// Completes the session, releases the slot, then notifies the registered owner.
    /// The fee is computed by the server unless a Manager/Admin overrides it with a reason, and a plate mismatch
    /// is refused unless the operator confirms it; both cases are written to the warning log for audit. A prepaid booking
    /// is deducted and then completed; a monthly pass makes the stay free while in force, charges only the time after it
    /// ends, and is never completed (US-5.1). A walk-in must show its ticket number and a pass holder the pass code,
    /// unless the operator records why the driver lost it (US-5.5).
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resulting DTO.</returns>
    /// <exception cref="NotFoundException">No active session matches the request (404).</exception>
    /// <exception cref="ConflictException">The session is at another lot, already closed, or the plates differ without confirmation (400, CONFLICT / PLATE_MISMATCH).</exception>
    /// <exception cref="BadRequestException">An exit image is not JPEG/PNG (400, INVALID_IMAGE_FORMAT), or the walk-in ticket or pass code is missing or wrong (400, EXIT_CODE_REQUIRED / EXIT_CODE_MISMATCH).</exception>
    public async Task<ParkingSessionDto> Handle(ConfirmCheckOutCommand request, CancellationToken cancellationToken)
    {
        var session = await FindSessionAsync(request, cancellationToken);

        if (session == null)
        {
            throw new NotFoundException(
                $"Không tìm thấy phiên đỗ xe đang hoạt động cho biển số '{request.EntryLicensePlate ?? request.ExitLicensePlate}' tại bãi đỗ này.");
        }

        if (request.ParkingLotId.HasValue && request.ParkingLotId.Value != Guid.Empty && session.ParkingLotId != request.ParkingLotId.Value)
        {
            throw new ConflictException("Phiên đỗ xe này thuộc bãi đỗ khác, không thể Check-out tại bãi đỗ hiện tại.");
        }

        if (session.Status != ParkingSessionStatus.Active)
        {
            throw new ConflictException("Phiên đỗ xe này đã được Check-out trước đó.");
        }

        var plateMatches = string.Equals(
            session.NormalizedEntryPlate,
            LicensePlateNormalizer.Normalize(request.ExitLicensePlate),
            StringComparison.OrdinalIgnoreCase);
        if (!plateMatches && !request.ConfirmPlateMismatch)
        {
            throw new ConflictException(SessionMessages.PlateMismatch, ErrorCodes.PlateMismatch);
        }

        // A booked stay is linked at check-in; any other stay is matched by plate to find a monthly pass.
        PrepaidBookingInfo? plateBooking = null;
        var plateBookingLooked = false;
        if (session.ReservationId == null && _prepaidBookings != null)
        {
            // A stay that ran into its booking window counts as that booking (early entry), not as a walk-in.
            plateBooking = await _prepaidBookings.FindForStayAsync(
                session.EntryLicensePlate, session.ParkingLotId, session.EntryTimeUtc, _time.GetUtcNow().UtcDateTime, cancellationToken);
            plateBookingLooked = true;
        }

        var lostTicketReason = ExitTicketCheck.Verify(session, plateBooking, request.ExitTicketCode, request.LostTicketReason);

        // Validate every image before writing anything, so a rejected upload leaves the session untouched.
        string? exitFullContentType = null;
        if (request.FullImageBytes is { Length: > 0 })
        {
            exitFullContentType = SessionImageFormat.RequireSupported(request.FullImageBytes);
        }

        var croppedBytes = SessionImageFormat.TryDecodeDataUrl(request.CroppedPlateDataUrl, out _);
        string? croppedContentType = null;
        if (croppedBytes is { Length: > 0 })
        {
            croppedContentType = SessionImageFormat.RequireSupported(croppedBytes);
        }

        // 1. Upload Exit Full Image & Exit Cropped Plate Image
        string? exitFullPath = null;
        if (exitFullContentType != null)
        {
            exitFullPath = await _imageStorage.UploadAsync(
                session.Id,
                "exit-full",
                request.FullImageBytes!,
                exitFullContentType,
                cancellationToken);
        }

        string? exitPlatePath = null;
        if (croppedContentType != null)
        {
            exitPlatePath = await _imageStorage.UploadAsync(
                session.Id,
                "exit-plate",
                croppedBytes!,
                croppedContentType,
                cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(exitFullPath))
        {
            exitPlatePath = exitFullPath;
        }

        // 2. Complete session in Domain
        var exitTimeUtc = _time.GetUtcNow().UtcDateTime;
        // Fee of the whole stay from the snapshot (peak hours by time segment when the schedule was captured at entry)
        var computedFeeVnd = session.CalculateFeeAt(exitTimeUtc).FeeVnd;
        var overrideFeeVnd = ResolveFeeOverride(request);
        var overrideReason = overrideFeeVnd.HasValue ? request.FeeOverrideReason!.Trim() : null;
        var notes = overrideReason != null ? $"Lý do chỉnh phí: {overrideReason}" : null;

        // A manager's override is final; otherwise a booking paid in full at reservation time is deducted.
        // Sessions linked at check-in carry ReservationId; older ones are still matched by plate + lot + entry time.
        PrepaidBookingInfo? prepaid = null;
        if (!overrideFeeVnd.HasValue && computedFeeVnd > 0 && _prepaidBookings != null)
        {
            prepaid = plateBookingLooked
                ? plateBooking
                : await _prepaidBookings.FindAsync(session.EntryLicensePlate, session.ParkingLotId, session.EntryTimeUtc, cancellationToken);
            if (prepaid != null && session.ReservationId is { } linkedId && linkedId != prepaid.ReservationId)
            {
                _logger.LogWarning(
                    "Booking found by plate differs from the one linked at check-in; not deducting. SessionId={SessionId} Linked={Linked} Found={Found}",
                    session.Id, linkedId, prepaid.ReservationId);
                prepaid = null;
            }

            if (prepaid is { IsMonthly: false } && session.ReservationId == null)
            {
                if (await _sessionRepository.ExistsByReservationIdAsync(prepaid.ReservationId, cancellationToken))
                {
                    _logger.LogWarning("Reservation {ReservationId} is already linked to a session; not deducting.", prepaid.ReservationId);
                    prepaid = null;
                }
                else
                {
                    session.LinkReservation(prepaid.ReservationId);
                }
            }

            if (prepaid is { SegmentedPricing: false } && session.PeakWindowsJson != null)
            {
                // Booked before time-segmented peak pricing: the stay keeps the old rule (decision 20/11, H2)
                session.UseWholeStayPricing();
                computedFeeVnd = session.CalculateFeeAt(exitTimeUtc).FeeVnd;
            }

            if (prepaid is { IsMonthly: true })
            {
                // US-5.1: a monthly pass makes the stay free while in force; only the time after it ends is charged.
                overrideFeeVnd = MonthlyPassFee.Owed(session.EntryTimeUtc, exitTimeUtc, prepaid, session.GetPricingSnapshot());
                notes = MonthlyPassFee.Note(prepaid, computedFeeVnd, overrideFeeVnd.Value);
            }
            else if (prepaid is { PrepaidAmountVnd: > 0 })
            {
                overrideFeeVnd = PrepaidBookingFee.Remaining(computedFeeVnd, prepaid, session.EntryTimeUtc, exitTimeUtc);
                notes = PrepaidBookingFee.Note(prepaid, computedFeeVnd, overrideFeeVnd.Value);
            }
        }

        if (lostTicketReason != null)
        {
            var lostNote = $"Khách mất vé: {lostTicketReason}";
            notes = notes == null ? lostNote : $"{notes} {lostNote}";
        }

        session.CompleteCheckOut(
            exitLicensePlate: request.ExitLicensePlate,
            exitFullImagePath: exitFullPath,
            exitCroppedPlatePath: exitPlatePath,
            exitConfidence: request.Confidence,
            checkOutStaffId: request.StaffUserId,
            checkOutStaffName: request.StaffName,
            exitTimeUtc: exitTimeUtc,
            overriddenFeeVnd: overrideFeeVnd,
            notes: notes,
            feeSetManually: overrideReason != null);

        if (overrideReason != null)
        {
            _auditTrail?.Record(new AuditEntry(AuditModules.Session, AuditActions.SessionFeeOverride, "ParkingSession", session.Id.ToString())
            {
                LotId = session.ParkingLotId,
                Reason = overrideReason,
                Before = new { computedFeeVnd },
                After = new { chargedFeeVnd = session.TotalFeeVnd, plate = session.EntryLicensePlate }
            });
        }
        await _sessionRepository.UpdateAsync(session, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (prepaid is { IsMonthly: true })
        {
            // The pass keeps covering stays until it ends, so it is never completed at check-out.
            _logger.LogInformation(
                "Check-out covered by a monthly pass. SessionId={SessionId} ReservationId={ReservationId} ComputedFeeVnd={ComputedFee} FinalFeeVnd={FinalFee}",
                session.Id, prepaid.ReservationId, computedFeeVnd, session.TotalFeeVnd);
        }
        else if (prepaid is { PrepaidAmountVnd: > 0 })
        {
            _logger.LogInformation(
                "Check-out deducted a prepaid booking. SessionId={SessionId} ReservationId={ReservationId} ComputedFeeVnd={ComputedFee} PrepaidVnd={Prepaid} FinalFeeVnd={FinalFee}",
                session.Id, prepaid.ReservationId, computedFeeVnd, prepaid.PrepaidAmountVnd, session.TotalFeeVnd);

            // One prepayment covers one stay: Booking stops offering it after this call (failure is only logged by the client).
            await _prepaidBookings!.CompleteReservationAsync(session.ReservationId ?? prepaid.ReservationId, session.Id, cancellationToken);
        }
        else if (session.ReservationId is { } linkedReservationId && _prepaidBookings != null)
        {
            // The booked car came and left inside the free grace period (fee 0, nothing deducted); the booking
            // was still used, so it must not stay Confirmed and cover another stay or hold the slot (F2).
            await _prepaidBookings.CompleteReservationAsync(linkedReservationId, session.Id, cancellationToken);
        }

        if (prepaid is not { PrepaidAmountVnd: > 0 } && overrideFeeVnd.HasValue)
        {
            _logger.LogWarning(
                "Check-out fee overridden. UserId={UserId} Role={Role} SessionId={SessionId} ComputedFeeVnd={ComputedFee} FinalFeeVnd={FinalFee} Reason={Reason}",
                request.StaffUserId, request.CallerRole, session.Id, computedFeeVnd, session.TotalFeeVnd, overrideReason);
        }

        if (lostTicketReason != null)
        {
            _logger.LogWarning(
                "Check-out without the ticket or pass code (lost ticket). UserId={UserId} Role={Role} SessionId={SessionId} Reason={Reason}",
                request.StaffUserId, request.CallerRole, session.Id, lostTicketReason);
        }

        if (!plateMatches)
        {
            _logger.LogWarning(
                "Check-out closed with a plate mismatch confirmed by the operator. UserId={UserId} Role={Role} SessionId={SessionId}",
                request.StaffUserId, request.CallerRole, session.Id);
        }

        // 3. Release slot in Parking Service via gRPC (triggers SignalR broadcast to 3D/2D map)
        await _parkingLotGateway.ReleaseSlotAsync(
            session.SlotId,
            session.SlotCode,
            session.ParkingLotId,
            session.Id,
            cancellationToken);

        // Notify last so a slow or failing send never delays freeing the slot on the live map.
        if (SessionNotifications.CheckedOut(session) is { } notification)
        {
            await _notifications.SendAsync(notification, cancellationToken);
        }

        return ParkingSessionDto.From(session);
    }

    /// <summary>
    /// Finds the session to close. A given session ID or entry plate is used alone, so a wrong pick never
    /// falls through to another vehicle; the slot code is only tried at a known lot when nothing else identifies the car.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session, or null when none matches.</returns>
    private async Task<Domain.Entities.ParkingSession?> FindSessionAsync(ConfirmCheckOutCommand request, CancellationToken cancellationToken)
    {
        if (request.SessionId.HasValue && request.SessionId.Value != Guid.Empty)
        {
            return await _sessionRepository.GetByIdAsync(request.SessionId.Value, cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(request.EntryLicensePlate))
        {
            var normEntry = LicensePlateNormalizer.Normalize(request.EntryLicensePlate);
            return await _sessionRepository.GetActiveByNormalizedPlateAsync(normEntry, request.ParkingLotId, cancellationToken);
        }

        Domain.Entities.ParkingSession? session = null;
        if (!string.IsNullOrWhiteSpace(request.ExitLicensePlate))
        {
            var normExit = LicensePlateNormalizer.Normalize(request.ExitLicensePlate);
            session = await _sessionRepository.GetActiveByNormalizedPlateAsync(normExit, request.ParkingLotId, cancellationToken);
        }

        var hasLot = request.ParkingLotId.HasValue && request.ParkingLotId.Value != Guid.Empty;
        if (session == null && hasLot && !string.IsNullOrWhiteSpace(request.AssignedSlot))
        {
            session = await _sessionRepository.GetActiveBySlotCodeAsync(request.AssignedSlot, request.ParkingLotId, cancellationToken);
        }

        return session;
    }

    /// <summary>
    /// Returns the requested fee only for a Manager/Admin who gave a reason; otherwise the computed fee is kept.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <returns>The fee override in VND, or null to use the computed fee.</returns>
    private long? ResolveFeeOverride(ConfirmCheckOutCommand request)
    {
        if (!request.TotalFeeVnd.HasValue)
        {
            return null;
        }

        if (SessionRoles.CanOverrideFee(request.CallerRole) && !string.IsNullOrWhiteSpace(request.FeeOverrideReason))
        {
            return request.TotalFeeVnd.Value;
        }

        _logger.LogWarning(
            "Ignored check-out fee from client. UserId={UserId} Role={Role} SessionId={SessionId}",
            request.StaffUserId, request.CallerRole, request.SessionId);
        return null;
    }
}
