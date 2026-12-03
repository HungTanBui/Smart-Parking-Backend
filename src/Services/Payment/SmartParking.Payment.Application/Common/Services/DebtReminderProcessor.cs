using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Settings;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Evaluates unpaid completed parking sessions and expired debt settlement transactions,
/// dispatching staged reminder notifications (<c>r1</c>, <c>r2</c>, <c>r3</c>) idempotently.
/// </summary>
public sealed class DebtReminderProcessor
{
    private readonly ISessionGateway _sessionGateway;
    private readonly IPaymentRepository _paymentRepository;
    private readonly INotificationSender _notificationSender;
    private readonly ILogger<DebtReminderProcessor> _logger;
    private readonly DebtReminderOptions _options;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="DebtReminderProcessor"/>.
    /// </summary>
    /// <param name="sessionGateway">Session gRPC gateway.</param>
    /// <param name="paymentRepository">Payment repository.</param>
    /// <param name="notificationSender">Notification sender.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="options">Optional debt reminder options.</param>
    /// <param name="timeProvider">Optional time provider; defaults to <see cref="TimeProvider.System"/>.</param>
    public DebtReminderProcessor(
        ISessionGateway sessionGateway,
        IPaymentRepository paymentRepository,
        INotificationSender notificationSender,
        ILogger<DebtReminderProcessor> logger,
        DebtReminderOptions? options = null,
        TimeProvider? timeProvider = null)
    {
        _sessionGateway = sessionGateway;
        _paymentRepository = paymentRepository;
        _notificationSender = notificationSender;
        _logger = logger;
        _options = options ?? new DebtReminderOptions();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Queries candidate unpaid sessions and expired debt payments, filters out already-paid references,
    /// determines each debtor's highest reached reminder stage, and dispatches notifications.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of reminder notifications dispatched.</returns>
    public async Task<int> ProcessAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return 0;
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var lookbackDays = Math.Max(1, _options.LookbackDays);
        var firstReminderMinutes = Math.Max(1, _options.FirstReminderMinutes);
        var batchSize = Math.Max(1, _options.BatchSize);

        var completedAfterUtc = now.AddDays(-lookbackDays);
        var completedBeforeUtc = now.AddMinutes(-firstReminderMinutes);

        var sessions = await _sessionGateway.GetCompletedSessionsWithFeeAsync(
            completedAfterUtc,
            completedBeforeUtc,
            batchSize,
            cancellationToken);

        var expiredDebts = await _paymentRepository.GetExpiredDebtTransactionsAsync(
            completedAfterUtc,
            cancellationToken);

        var candidates = BuildCandidates(sessions, expiredDebts);
        if (candidates.Count == 0)
        {
            return 0;
        }

        var referenceIds = candidates.Keys.Select(id => id.ToString()).ToList();
        var paidReferenceIds = await _paymentRepository.GetPaidOrderReferenceIdsAsync(referenceIds, cancellationToken);

        var dispatched = 0;
        foreach (var candidate in candidates.Values)
        {
            if (paidReferenceIds.Contains(candidate.SessionId.ToString()))
            {
                continue;
            }

            var stage = ResolveStage(candidate, now);
            var notification = PaymentNotifications.DebtReminder(
                candidate.UserId,
                candidate.SessionId,
                candidate.SessionCode,
                candidate.AmountVnd,
                stage);

            try
            {
                await _notificationSender.SendAsync(notification, cancellationToken);
                dispatched++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to dispatch debt reminder {Stage} for SessionId {SessionId}.",
                    stage,
                    candidate.SessionId);
            }
        }

        return dispatched;
    }

    private static Dictionary<Guid, DebtCandidate> BuildCandidates(
        IReadOnlyList<CompletedSessionDebtInfo> sessions,
        IReadOnlyList<Domain.Entities.PaymentTransaction> expiredDebts)
    {
        var candidates = new Dictionary<Guid, DebtCandidate>();

        foreach (var session in sessions)
        {
            if (session.SessionId == Guid.Empty || session.OwnerUserId == Guid.Empty || session.TotalFeeVnd <= 0)
            {
                continue;
            }

            candidates[session.SessionId] = new DebtCandidate(
                UserId: session.OwnerUserId,
                SessionId: session.SessionId,
                SessionCode: session.SessionCode,
                AmountVnd: session.TotalFeeVnd,
                ReferenceTimeUtc: session.ExitTimeUtc,
                IsExpiredDebt: false,
                ExpiredAtUtc: null);
        }

        foreach (var tx in expiredDebts)
        {
            if (!tx.UserId.HasValue || tx.UserId.Value == Guid.Empty ||
                string.IsNullOrWhiteSpace(tx.OrderReferenceId) ||
                !Guid.TryParse(tx.OrderReferenceId, out var sessionId) ||
                sessionId == Guid.Empty)
            {
                continue;
            }

            var expiredAtUtc = tx.ExpiredAtUtc ?? tx.CreatedAt;
            if (candidates.TryGetValue(sessionId, out var existing))
            {
                candidates[sessionId] = existing with
                {
                    IsExpiredDebt = true,
                    ExpiredAtUtc = expiredAtUtc
                };
                continue;
            }

            var amountVnd = (long)Math.Round(tx.Amount, 0, MidpointRounding.AwayFromZero);
            if (amountVnd <= 0)
            {
                continue;
            }

            candidates[sessionId] = new DebtCandidate(
                UserId: tx.UserId.Value,
                SessionId: sessionId,
                SessionCode: sessionId.ToString("N")[..8].ToUpperInvariant(),
                AmountVnd: amountVnd,
                ReferenceTimeUtc: expiredAtUtc,
                IsExpiredDebt: true,
                ExpiredAtUtc: expiredAtUtc);
        }

        return candidates;
    }

    private string ResolveStage(DebtCandidate candidate, DateTime nowUtc)
    {
        var elapsed = nowUtc - candidate.ReferenceTimeUtc;
        var expiredElapsed = candidate.ExpiredAtUtc.HasValue
            ? nowUtc - candidate.ExpiredAtUtc.Value
            : TimeSpan.Zero;

        if (elapsed >= TimeSpan.FromHours(_options.ThirdReminderHours) ||
            (candidate.IsExpiredDebt && expiredElapsed >= TimeSpan.FromHours(24)))
        {
            return "r3";
        }

        if (elapsed >= TimeSpan.FromHours(_options.SecondReminderHours))
        {
            return "r2";
        }

        return "r1";
    }

    private sealed record DebtCandidate(
        Guid UserId,
        Guid SessionId,
        string SessionCode,
        long AmountVnd,
        DateTime ReferenceTimeUtc,
        bool IsExpiredDebt,
        DateTime? ExpiredAtUtc);
}
