using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Images;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Violations;
using SmartParking.Session.Domain.Entities;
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
    private readonly ICheckoutSyncTaskRepository? _syncTaskRepository;
    private readonly IAuditTrail? _auditTrail;
    private readonly ISessionPaymentGateway? _paymentGateway;
    private readonly ILostTicketDocumentRepository? _lostTicketDocuments;
    private readonly ISlotViolationRepository? _violationRepository;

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
    /// <param name="prepaidBookings">Optional Booking lookup used to resolve prepaid deductions and completions.</param>
    /// <param name="syncTaskRepository">Optional outbox repository storing retryable check-out synchronization tasks.</param>
    /// <param name="auditTrail">Audit trail for fee overrides.</param>
    /// <param name="paymentGateway">Optional Payment gRPC gateway for auto-recording non-zero session fees.</param>
    /// <param name="lostTicketDocuments">Repository validating uploaded lost-ticket document ids.</param>
    /// <param name="violationRepository">Optional violation repository for cancelling pending relocations on checkout.</param>
    public ConfirmCheckOutCommandHandler(
        IParkingSessionRepository sessionRepository,
        IUnitOfWork unitOfWork,
        ISessionImageStorage imageStorage,
        IParkingLotGrpcGateway parkingLotGateway,
        INotificationSender notifications,
        ILogger<ConfirmCheckOutCommandHandler> logger,
        TimeProvider? timeProvider = null,
        IPrepaidBookingLookup? prepaidBookings = null,
        ICheckoutSyncTaskRepository? syncTaskRepository = null,
        IAuditTrail? auditTrail = null,
        ISessionPaymentGateway? paymentGateway = null,
        ILostTicketDocumentRepository? lostTicketDocuments = null,
        ISlotViolationRepository? violationRepository = null)
    {
        _auditTrail = auditTrail;
        _paymentGateway = paymentGateway;
        _lostTicketDocuments = lostTicketDocuments;
        _violationRepository = violationRepository;
        _prepaidBookings = prepaidBookings;
        _syncTaskRepository = syncTaskRepository;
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
    /// unless the operator records why a walk-in driver lost it and attaches identity documents (US-5.5).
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

        if (_violationRepository != null &&
            await _violationRepository.HasPendingSlotReleaseAsync(session.Id, cancellationToken))
        {
            throw new ConflictException("Đang xử lý gỡ ô đậu sai. Vui lòng hoàn tất yêu cầu trước khi check-out.");
        }

        var plateMatches = string.Equals(
            session.NormalizedEntryPlate,
            LicensePlateNormalizer.Normalize(request.ExitLicensePlate),
            StringComparison.OrdinalIgnoreCase);
        if (!plateMatches && !request.ConfirmPlateMismatch)
        {
            throw new ConflictException(SessionMessages.PlateMismatch, ErrorCodes.PlateMismatch);
        }

        // A booked stay is linked at check-in; an early-entry stay overlapping its booking window is credited too.
        var checkOutNowUtc = _time.GetUtcNow().UtcDateTime;
        PrepaidBookingLookupResult? plateLookup = null;
        PrepaidBookingInfo? plateBooking = null;
        if (session.ReservationId == null && _prepaidBookings != null)
        {
            plateLookup = await _prepaidBookings.LookupForSessionSafeAsync(session, cancellationToken, untilUtc: checkOutNowUtc);
            if (plateLookup.Status == PrepaidLookupStatus.Found)
            {
                plateBooking = plateLookup.Booking;
            }
        }

        var lostTicketReason = ExitTicketCheck.Verify(session, plateBooking, request.ExitTicketCode, request.LostTicketReason);
        var lostDocumentIds = request.LostTicketDocumentIds ?? Array.Empty<Guid>();
        if (lostTicketReason != null)
        {
            if (lostDocumentIds.Count == 0) throw new BadRequestException(SessionMessages.LostTicketDocumentIdsRequired);
            var validIds = _lostTicketDocuments == null
                ? Array.Empty<Guid>()
                : await _lostTicketDocuments.GetValidIdsAsync(session.Id, lostDocumentIds, checkOutNowUtc, cancellationToken);
            if (validIds.Count != lostDocumentIds.Distinct().Count() || validIds.Count != lostDocumentIds.Count)
                throw new BadRequestException(SessionMessages.LostTicketDocumentIdsInvalid);
        }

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

        // Both exit images have been validated and can be uploaded concurrently.
        var fullImageTask = exitFullContentType != null
            ? _imageStorage.UploadAsync(session.Id, "exit-full", request.FullImageBytes!, exitFullContentType, cancellationToken)
            : Task.FromResult(string.Empty);
        var plateImageTask = croppedContentType != null
            ? _imageStorage.UploadAsync(session.Id, "exit-plate", croppedBytes!, croppedContentType, cancellationToken)
            : Task.FromResult(string.Empty);

        await Task.WhenAll(fullImageTask, plateImageTask);

        var exitFullPath = exitFullContentType != null ? await fullImageTask : null;
        var exitPlatePath = croppedContentType != null
            ? await plateImageTask
            : string.IsNullOrWhiteSpace(exitFullPath) ? null : exitFullPath;

        // 2. Complete session in Domain
        var exitTimeUtc = _time.GetUtcNow().UtcDateTime;
        // Fee of the whole stay from the snapshot (peak hours by time segment when the schedule was captured at entry)
        var computedFee = session.CalculateFeeAt(exitTimeUtc);
        var computedFeeVnd = computedFee.FeeVnd;
        var overrideFeeVnd = ResolveFeeOverride(request);
        var overrideReason = overrideFeeVnd.HasValue ? request.FeeOverrideReason!.Trim() : null;
        var notes = overrideReason != null ? $"Lý do chỉnh phí: {overrideReason}" : null;

        // A manager's override is final; otherwise check prepaid coverage prioritizing the session-linked booking ID.
        // If Booking cannot be reached when a fee > 0 is computed, preserve ExitTimeUtc and defer to outbox reconciliation.
        PrepaidBookingInfo? prepaid = null;
        var feePendingReconciliation = false;
        var needsBookingCompletion = false;
        Guid? targetReservationId = session.ReservationId;

        if (!overrideFeeVnd.HasValue && _prepaidBookings != null)
        {
            if (computedFeeVnd == 0 && session.ReservationId is { } graceLinkedId)
            {
                var graceLookup = await _prepaidBookings.LookupByReservationIdAsync(graceLinkedId, cancellationToken);
                if (graceLookup != null)
                {
                    if (graceLookup.Status == PrepaidLookupStatus.Found && graceLookup.Booking is { IsMonthly: true })
                    {
                        prepaid = graceLookup.Booking;
                        needsBookingCompletion = false;
                    }
                    else if (graceLookup.Status is PrepaidLookupStatus.Found or PrepaidLookupStatus.ServiceUnavailable)
                    {
                        prepaid = graceLookup.Booking;
                        needsBookingCompletion = true;
                    }
                }
                else
                {
                    // Unconfigured test double without LookupByReservationIdAsync: preserve legacy grace-period completion.
                    needsBookingCompletion = true;
                }
            }
            else if (computedFeeVnd > 0)
            {
                var lookupResult = plateLookup ?? await _prepaidBookings.LookupForSessionSafeAsync(session, cancellationToken, untilUtc: exitTimeUtc);
                if (lookupResult.Status == PrepaidLookupStatus.ServiceUnavailable)
                {
                    feePendingReconciliation = true;
                    needsBookingCompletion = true;
                }
                else if (lookupResult.Status == PrepaidLookupStatus.Found && lookupResult.Booking != null)
                {
                    prepaid = lookupResult.Booking;
                    if (prepaid is { IsMonthly: false } && session.ReservationId == null)
                    {
                        if (await _sessionRepository.ExistsByReservationIdAsync(prepaid.ReservationId, cancellationToken))
                        {
                            _logger.LogWarning("Reservation {ReservationId} is already linked to a session; not deducting.", prepaid.ReservationId);
                            prepaid = null;
                        }
                        else
                        {
                            session.LinkReservation(prepaid.ReservationId, prepaid.EndTimeUtc);
                            if (prepaid.EndTimeUtc.HasValue)
                            {
                                computedFee = session.CalculateFeeAt(exitTimeUtc);
                                computedFeeVnd = computedFee.FeeVnd;
                            }
                        }
                    }

                    if (prepaid != null)
                    {
                        if (prepaid is { SegmentedPricing: false } && session.PeakWindowsJson != null)
                        {
                            // Booked before time-segmented peak pricing: the stay keeps the old rule (decision 20/11, H2)
                            session.UseWholeStayPricing();
                            computedFee = session.CalculateFeeAt(exitTimeUtc);
                            computedFeeVnd = computedFee.FeeVnd;
                        }

                        targetReservationId ??= prepaid.ReservationId;

                        if (prepaid.IsMonthly)
                        {
                            // US-5.1: a monthly pass makes the stay free while in force; only the time after it ends is charged.
                            overrideFeeVnd = MonthlyPassFee.Owed(session.EntryTimeUtc, exitTimeUtc, prepaid, session.GetPricingSnapshot());
                            notes = MonthlyPassFee.Note(prepaid, computedFeeVnd, overrideFeeVnd.Value);
                            needsBookingCompletion = false;
                        }
                        else if (prepaid.PrepaidAmountVnd > 0)
                        {
                            overrideFeeVnd = PrepaidBookingFee.Remaining(computedFeeVnd, prepaid, session.EntryTimeUtc, exitTimeUtc, computedFee.PenaltySurchargeVnd);
                            notes = PrepaidBookingFee.Note(prepaid, computedFeeVnd, overrideFeeVnd.Value);
                            needsBookingCompletion = true;
                        }
                        else if (session.ReservationId.HasValue)
                        {
                            needsBookingCompletion = true;
                        }
                    }
                }
            }
        }

        if (lostTicketReason != null)
        {
            var lostNote = $"Khách mất vé: {lostTicketReason} (Số ảnh giấy tờ: {lostDocumentIds.Count})";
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
            feePendingReconciliation: feePendingReconciliation,
            feeSetManually: overrideReason != null);

        // A later retry must not charge a session that had no consent when staff checked it out.
        var hadAutoPayConsent = _paymentGateway != null && session.IsVehicleAutoPaymentCandidate
            && (feePendingReconciliation || session.TotalFeeVnd > 0)
            && await _paymentGateway.HasVehicleAutoPayConsentAsync(session, cancellationToken);
        CheckoutSyncTask? syncTask = null;
        if (_syncTaskRepository != null)
        {
            syncTask = CheckoutSyncTask.Create(
                sessionId: session.Id,
                parkingLotId: session.ParkingLotId,
                slotId: session.SlotId,
                slotCode: session.SlotCode,
                entryLicensePlate: session.EntryLicensePlate,
                reservationId: targetReservationId,
                needsFeeReconciliation: feePendingReconciliation,
                needsSlotRelease: !session.SlotReleased && session.SlotId != Guid.Empty,
                needsBookingCompletion: needsBookingCompletion,
                createdAtUtc: exitTimeUtc,
                needsPaymentRecording: _paymentGateway != null && (feePendingReconciliation || session.TotalFeeVnd > 0),
                nextRetryAtUtc: hadAutoPayConsent && !feePendingReconciliation
                    ? exitTimeUtc.AddSeconds(15)
                    : null);
            await _syncTaskRepository.AddAsync(syncTask, cancellationToken);
        }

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
        // Same save as the checkout: confirming it is what lets the vehicle out through the exit gate.
        _auditTrail?.Record(new AuditEntry(AuditModules.Session, AuditActions.GateExitOpen, "ExitGate", session.ParkingLotId.ToString())
        {
            LotId = session.ParkingLotId,
            Reason = lostTicketReason != null ? "LostTicket" : request.ConfirmPlateMismatch ? "PlateMismatchConfirmed" : null,
            After = new
            {
                sessionId = session.Id,
                plate = session.ExitLicensePlate ?? session.EntryLicensePlate,
                feeVnd = session.TotalFeeVnd,
                autoPay = hadAutoPayConsent,
                feePendingReconciliation,
                reservationId = targetReservationId
            }
        });
        if (hadAutoPayConsent)
        {
            session.MarkCheckoutPaymentPending();
        }
        await _sessionRepository.UpdateAsync(session, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        string? syncFailure = null;
        if (feePendingReconciliation)
        {
            syncFailure = "Booking Service tạm thời không phản hồi khi kiểm tra bằng chứng trả trước.";
        }
        else if (prepaid is { IsMonthly: true })
        {
            // The pass keeps covering stays until it ends, so it is never completed at check-out.
            session.MarkBookingCompleted();
            syncTask?.SkipBookingCompletion();
            _logger.LogInformation(
                "Check-out covered by a monthly pass. SessionId={SessionId} ReservationId={ReservationId} ComputedFeeVnd={ComputedFee} FinalFeeVnd={FinalFee}",
                session.Id, prepaid.ReservationId, computedFeeVnd, session.TotalFeeVnd);
        }
        else if (needsBookingCompletion && targetReservationId is { } completeResId && completeResId != Guid.Empty && _prepaidBookings != null)
        {
            if (prepaid is { PrepaidAmountVnd: > 0 })
            {
                _logger.LogInformation(
                    "Check-out deducted a prepaid booking. SessionId={SessionId} ReservationId={ReservationId} ComputedFeeVnd={ComputedFee} PrepaidVnd={Prepaid} FinalFeeVnd={FinalFee}",
                    session.Id, prepaid.ReservationId, computedFeeVnd, prepaid.PrepaidAmountVnd, session.TotalFeeVnd);
            }

            var completionResult = await _prepaidBookings.CompleteReservationSafeAsync(completeResId, session.Id, cancellationToken);
            if (completionResult.Success)
            {
                session.MarkBookingCompleted();
                syncTask?.MarkBookingCompleted();
            }
            else if (completionResult.IsTransientFailure)
            {
                syncFailure ??= completionResult.Message ?? "Không thể kết nối Booking Service để hoàn tất đặt chỗ.";
            }
            else
            {
                syncTask?.SkipBookingCompletion();
            }
        }
        else
        {
            syncTask?.SkipBookingCompletion();
        }

        if (!feePendingReconciliation && prepaid is not { PrepaidAmountVnd: > 0 } && overrideFeeVnd.HasValue)
        {
            _logger.LogWarning(
                "Check-out fee overridden. UserId={UserId} Role={Role} SessionId={SessionId} ComputedFeeVnd={ComputedFee} FinalFeeVnd={FinalFee} Reason={Reason}",
                request.StaffUserId, request.CallerRole, session.Id, computedFeeVnd, session.TotalFeeVnd, overrideReason);
        }

        if (lostTicketReason != null)
        {
            _logger.LogWarning(
                "Check-out without the walk-in ticket (lost ticket). UserId={UserId} Role={Role} SessionId={SessionId} DocumentCount={DocumentCount}",
                request.StaffUserId, request.CallerRole, session.Id, lostDocumentIds.Count);
        }

        if (!plateMatches)
        {
            _logger.LogWarning(
                "Check-out closed with a plate mismatch confirmed by the operator. UserId={UserId} Role={Role} SessionId={SessionId}",
                request.StaffUserId, request.CallerRole, session.Id);
        }

        // 3. Release slot in Parking Service via gRPC (triggers SignalR broadcast to 3D/2D map)
        var releaseResult = session.SlotReleased || session.SlotId == Guid.Empty
            ? new ReleaseSlotResult(true, string.Empty)
            : await _parkingLotGateway.ReleaseSlotForPlateSafeAsync(
            session.SlotId,
            session.SlotCode,
            session.ParkingLotId,
            session.Id,
            session.EntryLicensePlate,
            cancellationToken);

        if (releaseResult.Success)
        {
            session.MarkSlotReleased();
            syncTask?.MarkSlotReleased();
        }
        else
        {
            syncFailure ??= string.IsNullOrWhiteSpace(releaseResult.Message)
                ? $"Parking Service chưa giải phóng được ô {session.SlotCode}."
                : releaseResult.Message;
        }

        // 4. Auto-record non-zero session fee in Payment Service for lot revenue accounting
        if (!feePendingReconciliation && _paymentGateway != null)
        {
            if (session.TotalFeeVnd > 0)
            {
                var paymentResult = hadAutoPayConsent
                    ? await _paymentGateway.RecordRegisteredSessionPaymentAsync(session, cancellationToken)
                    : await _paymentGateway.RecordSessionCashPaymentSafeAsync(
                        session.Id,
                        session.ParkingLotId,
                        session.TotalFeeVnd,
                        session.CheckOutStaffId,
                        session.OwnerUserId,
                        session.ExitLicensePlate ?? session.EntryLicensePlate,
                        session.ExitTimeUtc ?? exitTimeUtc,
                        cancellationToken);

                if (paymentResult == null || paymentResult.Success)
                {
                    session.ResolveCheckoutPayment(paymentResult?.PaidWithWallet == true);
                    syncTask?.MarkPaymentRecorded();
                }
                else if (paymentResult.IsTransientFailure)
                {
                    syncFailure ??= string.IsNullOrWhiteSpace(paymentResult.Message)
                        ? "Không thể kết nối Payment Service để ghi nhận phí gửi xe."
                        : paymentResult.Message;
                }
                else
                {
                    _logger.LogWarning(
                        "Payment Service refused auto fee recording on check-out for Session={SessionId}: {Message}",
                        session.Id, paymentResult.Message);
                    session.ResolveCheckoutPayment(false);
                    syncTask?.SkipPaymentRecording();
                }
            }
            else
            {
                syncTask?.SkipPaymentRecording();
            }
        }

        if (_syncTaskRepository != null && syncTask != null)
        {
            if (syncTask.IsFullySynced)
            {
                syncTask.MarkAllCompleted(_time.GetUtcNow().UtcDateTime);
            }
            else if (!string.IsNullOrWhiteSpace(syncFailure))
            {
                syncTask.RecordFailure(syncFailure, _time.GetUtcNow().UtcDateTime);
            }

            await _sessionRepository.UpdateAsync(session, cancellationToken);
            await _syncTaskRepository.UpdateAsync(syncTask, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await PendingViolationCheckoutCleanup.CancelPendingOnCheckoutAsync(
            _violationRepository,
            _parkingLotGateway,
            _unitOfWork,
            _logger,
            session,
            request.StaffUserId,
            request.StaffName,
            cancellationToken);

        // Notify last only once a final fee has been determined; pending-fee check-outs notify after reconciliation.
        if (!session.FeePendingReconciliation && SessionNotifications.CheckedOut(session) is { } notification)
        {
            await _notifications.SendAsync(notification, cancellationToken);
        }

        if ((!plateMatches || lostTicketReason != null) &&
            SessionNotifications.CheckoutSecurityAlert(session, !plateMatches, lostTicketReason != null) is { } securityAlert)
        {
            await _notifications.SendAsync(securityAlert, cancellationToken);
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
