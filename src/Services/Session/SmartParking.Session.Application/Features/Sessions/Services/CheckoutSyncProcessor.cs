using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Violations;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Services;

/// <summary>
/// Processes pending <see cref="CheckoutSyncTask"/> outbox records so offline fee reconciliation,
/// Booking reservation completion, and Parking slot release converge idempotently once services recover.
/// </summary>
public sealed class CheckoutSyncProcessor
{
    private readonly ICheckoutSyncTaskRepository _syncTaskRepository;
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;
    private readonly ILogger<CheckoutSyncProcessor> _logger;
    private readonly IPrepaidBookingLookup? _prepaidBookings;
    private readonly TimeProvider _timeProvider;
    private readonly ISessionPaymentGateway? _paymentGateway;
    private readonly ISlotViolationRepository? _violationRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="CheckoutSyncProcessor"/>.
    /// </summary>
    /// <param name="syncTaskRepository">Check-out outbox repository.</param>
    /// <param name="sessionRepository">Parking session repository.</param>
    /// <param name="parkingLotGateway">Parking gRPC gateway.</param>
    /// <param name="unitOfWork">Unit of work for committing reconciled session and outbox state.</param>
    /// <param name="notifications">Notification sender.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="prepaidBookings">Optional prepaid booking lookup client.</param>
    /// <param name="timeProvider">Optional clock override.</param>
    /// <param name="paymentGateway">Optional Payment gRPC gateway for retrying session fee recording.</param>
    /// <param name="violationRepository">Optional violation repository for cancelling pending relocations on checkout sync.</param>
    public CheckoutSyncProcessor(
        ICheckoutSyncTaskRepository syncTaskRepository,
        IParkingSessionRepository sessionRepository,
        IParkingLotGrpcGateway parkingLotGateway,
        IUnitOfWork unitOfWork,
        INotificationSender notifications,
        ILogger<CheckoutSyncProcessor> logger,
        IPrepaidBookingLookup? prepaidBookings = null,
        TimeProvider? timeProvider = null,
        ISessionPaymentGateway? paymentGateway = null,
        ISlotViolationRepository? violationRepository = null)
    {
        _syncTaskRepository = syncTaskRepository;
        _sessionRepository = sessionRepository;
        _parkingLotGateway = parkingLotGateway;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
        _logger = logger;
        _prepaidBookings = prepaidBookings;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _paymentGateway = paymentGateway;
        _violationRepository = violationRepository;
    }

    /// <summary>
    /// Executes one sweep of due check-out synchronization tasks, reconciling deferred prepaid fees
    /// strictly against original check-out timestamps and retrying Booking/Parking synchronization safely.
    /// </summary>
    /// <param name="batchSize">Maximum tasks to process in this sweep.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of tasks that became completely synchronized during this sweep.</returns>
    public async Task<int> ProcessDueTasksAsync(int batchSize = 25, CancellationToken cancellationToken = default)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var dueTasks = await _syncTaskRepository.GetDueTasksAsync(nowUtc, batchSize, cancellationToken);
        if (dueTasks.Count == 0)
        {
            return 0;
        }

        var completedCount = 0;

        foreach (var task in dueTasks)
        {
            var session = await _sessionRepository.GetByIdAsync(task.SessionId, cancellationToken);
            if (session == null)
            {
                task.SkipBookingCompletion();
                task.MarkFeeReconciled();
                task.MarkSlotReleased();
                task.SkipPaymentRecording();
                task.MarkAllCompleted(nowUtc);
                await _syncTaskRepository.UpdateAsync(task, cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                completedCount++;
                continue;
            }

            var sessionModified = false;
            var reconciledNow = false;
            string? failureReason = null;

            if (task.NeedsFeeReconciliation && !task.FeeReconciled)
            {
                if (!session.FeePendingReconciliation)
                {
                    task.MarkFeeReconciled();
                }
                else if (_prepaidBookings == null)
                {
                    failureReason = "Prepaid booking gateway chưa sẵn sàng để đối soát phí.";
                }
                else
                {
                    var lookupResult = task.ReservationId is { } taskResId && taskResId != Guid.Empty &&
                                       (!session.ReservationId.HasValue || session.ReservationId.Value == Guid.Empty)
                        ? (await _prepaidBookings.LookupByReservationIdAsync(taskResId, cancellationToken)
                           ?? await _prepaidBookings.LookupForSessionSafeAsync(session, cancellationToken))
                        : await _prepaidBookings.LookupForSessionSafeAsync(session, cancellationToken);

                    if (lookupResult.Status == PrepaidLookupStatus.ServiceUnavailable)
                    {
                        failureReason = "Booking Service vẫn chưa sẵn sàng để đối soát phí.";
                    }
                    else
                    {
                        var exitTimeUtc = session.ExitTimeUtc ?? task.CreatedAtUtc;
                        var computedFee = session.CalculateFeeAt(exitTimeUtc);
                        var computedFeeVnd = computedFee.FeeVnd;
                        long finalFeeVnd = computedFeeVnd;
                        string? finalNote = null;
                        Guid? resolvedReservationId = null;

                        if (lookupResult.Status == PrepaidLookupStatus.Found && lookupResult.Booking != null)
                        {
                            var prepaid = lookupResult.Booking;
                            var isLegacyUnlinked = !session.ReservationId.HasValue || session.ReservationId.Value == Guid.Empty;
                            var alreadyConsumedByAnotherSession = isLegacyUnlinked &&
                                await _sessionRepository.ExistsByReservationIdAsync(prepaid.ReservationId, cancellationToken);

                            if (alreadyConsumedByAnotherSession)
                            {
                                _logger.LogWarning(
                                    "Booking {ReservationId} already linked to another session; keeping walk-in fee for legacy SessionId={SessionId}.",
                                    prepaid.ReservationId, session.Id);
                                task.SkipBookingCompletion();
                            }
                            else
                            {
                                if (prepaid is { SegmentedPricing: false } && session.PeakWindowsJson != null)
                                {
                                    session.UseWholeStayPricing();
                                    computedFee = session.CalculateFeeAt(exitTimeUtc);
                                    computedFeeVnd = computedFee.FeeVnd;
                                    finalFeeVnd = computedFeeVnd;
                                }

                                resolvedReservationId = prepaid.ReservationId;
                                task.SetReservationId(prepaid.ReservationId);

                                if (prepaid.IsMonthly)
                                {
                                    finalFeeVnd = MonthlyPassFee.Owed(session.EntryTimeUtc, exitTimeUtc, prepaid, session.GetPricingSnapshot());
                                    finalNote = MonthlyPassFee.Note(prepaid, computedFeeVnd, finalFeeVnd);
                                    session.MarkBookingCompleted();
                                    task.SkipBookingCompletion();
                                }
                                else if (prepaid.PrepaidAmountVnd > 0)
                                {
                                    finalFeeVnd = PrepaidBookingFee.Remaining(computedFeeVnd, prepaid, session.EntryTimeUtc, exitTimeUtc, computedFee.PenaltySurchargeVnd);
                                    finalNote = PrepaidBookingFee.Note(prepaid, computedFeeVnd, finalFeeVnd);
                                }
                            }
                        }
                        else
                        {
                            task.SkipBookingCompletion();
                        }

                        reconciledNow = session.ApplyReconciledFee(finalFeeVnd, resolvedReservationId, finalNote, nowUtc);
                        task.MarkFeeReconciled();
                        sessionModified = true;
                    }
                }
            }

            if (task.NeedsBookingCompletion && !task.BookingCompleted && (!task.NeedsFeeReconciliation || task.FeeReconciled))
            {
                var reservationId = task.ReservationId ?? session.ReservationId;
                if (!reservationId.HasValue || reservationId.Value == Guid.Empty || session.BookingCompleted)
                {
                    if (session.BookingCompleted)
                    {
                        task.MarkBookingCompleted();
                    }
                    else
                    {
                        task.SkipBookingCompletion();
                    }
                }
                else if (_prepaidBookings == null)
                {
                    failureReason ??= "Prepaid booking client chưa sẵn sàng để hoàn tất đặt chỗ.";
                }
                else
                {
                    var completion = await _prepaidBookings.CompleteReservationSafeAsync(
                        reservationId.Value, session.Id, cancellationToken);
                    if (completion.Success)
                    {
                        session.MarkBookingCompleted();
                        task.MarkBookingCompleted();
                        sessionModified = true;
                    }
                    else if (completion.IsTransientFailure)
                    {
                        failureReason ??= completion.Message ?? "Booking Service tạm lỗi khi hoàn tất đặt chỗ.";
                    }
                    else
                    {
                        _logger.LogWarning(
                            "Booking refused non-transient completion on outbox retry for Reservation={ReservationId}, Session={SessionId}: {Message}",
                            reservationId, session.Id, completion.Message);
                        task.SkipBookingCompletion();
                    }
                }
            }

            if (task.NeedsSlotRelease && !task.SlotReleased)
            {
                if (session.SlotReleased || task.SlotId == Guid.Empty || string.IsNullOrWhiteSpace(task.SlotCode))
                {
                    task.MarkSlotReleased();
                }
                else
                {
                    var releaseResult = await _parkingLotGateway.ReleaseSlotForPlateSafeAsync(
                        task.SlotId,
                        task.SlotCode,
                        task.ParkingLotId,
                        session.Id,
                        task.EntryLicensePlate,
                        cancellationToken);

                    if (releaseResult.Success)
                    {
                        session.MarkSlotReleased();
                        task.MarkSlotReleased();
                        sessionModified = true;
                    }
                    else
                    {
                        failureReason ??= string.IsNullOrWhiteSpace(releaseResult.Message)
                            ? $"Parking Service chưa giải phóng được ô {task.SlotCode}."
                            : releaseResult.Message;
                    }
                }
            }

            if (task.NeedsPaymentRecording && !task.PaymentRecorded && (!task.NeedsFeeReconciliation || task.FeeReconciled))
            {
                if (session.TotalFeeVnd <= 0 || _paymentGateway == null)
                {
                    session.ResolveCheckoutPayment(false);
                    sessionModified = true;
                    task.SkipPaymentRecording();
                }
                else
                {
                    var paymentResult = session.CheckoutPaymentStatus == "Pending"
                        ? await _paymentGateway.RecordRegisteredSessionPaymentAsync(session, cancellationToken)
                        : await _paymentGateway.RecordSessionCashPaymentSafeAsync(
                            session.Id,
                            session.ParkingLotId,
                            session.TotalFeeVnd,
                            session.CheckOutStaffId,
                            session.OwnerUserId,
                            session.ExitLicensePlate ?? session.EntryLicensePlate,
                            session.ExitTimeUtc ?? task.CreatedAtUtc,
                            cancellationToken);

                    if (paymentResult == null || paymentResult.Success)
                    {
                        session.ResolveCheckoutPayment(paymentResult?.PaidWithWallet == true);
                        sessionModified = true;
                        task.MarkPaymentRecorded();
                    }
                    else if (paymentResult.IsTransientFailure)
                    {
                        failureReason ??= string.IsNullOrWhiteSpace(paymentResult.Message)
                            ? "Payment Service tạm lỗi khi ghi nhận phí gửi xe."
                            : paymentResult.Message;
                    }
                    else
                    {
                        _logger.LogWarning(
                            "Payment refused non-transient session fee recording on outbox retry for Session={SessionId}: {Message}",
                            session.Id, paymentResult.Message);
                        session.ResolveCheckoutPayment(false);
                        sessionModified = true;
                        task.SkipPaymentRecording();
                    }
                }
            }

            if (task.IsFullySynced)
            {
                task.MarkAllCompleted(nowUtc);
                completedCount++;
            }
            else if (!string.IsNullOrWhiteSpace(failureReason))
            {
                task.RecordFailure(failureReason, nowUtc);
            }

            if (sessionModified)
            {
                await _sessionRepository.UpdateAsync(session, cancellationToken);
            }

            await _syncTaskRepository.UpdateAsync(task, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await PendingViolationCheckoutCleanup.CancelPendingOnCheckoutAsync(
                _violationRepository,
                _parkingLotGateway,
                _unitOfWork,
                _logger,
                session,
                session.CheckOutStaffId,
                session.CheckOutStaffName,
                cancellationToken);

            if (reconciledNow && SessionNotifications.CheckedOut(session) is { } notification)
            {
                try
                {
                    await _notifications.SendAsync(notification, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Best-effort notification failed after reconciling SessionId={SessionId}.", session.Id);
                }
            }
        }

        return completedCount;
    }
}
