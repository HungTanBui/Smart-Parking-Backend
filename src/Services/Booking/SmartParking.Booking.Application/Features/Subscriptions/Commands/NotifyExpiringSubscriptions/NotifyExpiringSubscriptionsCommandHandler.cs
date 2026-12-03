using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.Features.Reservations;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.NotifyExpiringSubscriptions;

/// <summary>
/// Handles sending pre-expiry notifications for active monthly subscriptions via Notification Service.
/// Guarantees at-most-once delivery per subscription period and lead-time milestone.
/// </summary>
public class NotifyExpiringSubscriptionsCommandHandler : IRequestHandler<NotifyExpiringSubscriptionsCommand, int>
{
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly INotificationSender _notifications;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<NotifyExpiringSubscriptionsCommandHandler> _logger;
    private readonly BookingOptions _options;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="NotifyExpiringSubscriptionsCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="notifications">Notification service sender.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="options">Optional booking options providing reminder lead days.</param>
    /// <param name="timeProvider">Optional clock used for deterministic UTC comparisons.</param>
    public NotifyExpiringSubscriptionsCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        INotificationSender notifications,
        IUnitOfWork unitOfWork,
        ILogger<NotifyExpiringSubscriptionsCommandHandler> logger,
        BookingOptions? options = null,
        TimeProvider? timeProvider = null)
    {
        _subscriptionRepository = subscriptionRepository;
        _notifications = notifications;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _options = options ?? new BookingOptions();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Finds active subscriptions within the configured reminder window before <c>EndDate</c>,
    /// skips already-reminded, cancelled, expired, or renewed passes, sends notifications, and persists tracking state.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of subscriptions notified during this run.</returns>
    public async Task<int> Handle(NotifyExpiringSubscriptionsCommand request, CancellationToken cancellationToken)
    {
        var daysBefore = _options.ExpiringReminderDaysBefore > 0
            ? _options.ExpiringReminderDaysBefore
            : BookingOptions.DefaultExpiringReminderDaysBefore;

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var windowEndUtc = nowUtc.AddDays(daysBefore);

        var candidates = await _subscriptionRepository.GetExpiringActiveSubscriptionsForReminderAsync(
            nowUtc, windowEndUtc, daysBefore, cancellationToken);

        if (candidates.Count == 0)
        {
            return 0;
        }

        var sentCount = 0;
        foreach (var sub in candidates)
        {
            if (sub.Status != SubscriptionStatus.Active || !sub.ShouldSendExpiryReminder(nowUtc, daysBefore))
            {
                continue;
            }

            if (await _subscriptionRepository.HasContinuationSubscriptionAsync(
                    sub.Id, sub.PlateNumber, sub.ParkingLotId, sub.EndDate, nowUtc, cancellationToken))
            {
                continue;
            }

            try
            {
                var message = ReservationNotifications.SubscriptionExpiringSoon(sub, daysBefore);
                var delivered = await _notifications.TrySendAsync(message, cancellationToken);
                if (!delivered)
                {
                    _logger.LogWarning(
                        "Expiry reminder notification for SubscriptionId={SubscriptionId} could not be delivered; will retry on next cycle.",
                        sub.Id);
                    continue;
                }

                sub.MarkExpiryReminderSent(sub.EndDate, daysBefore, nowUtc);
                _subscriptionRepository.Update(sub);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                sentCount++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(
                    ex,
                    "Failed while processing expiry reminder for SubscriptionId={SubscriptionId}.",
                    sub.Id);
            }
        }

        return sentCount;
    }
}
