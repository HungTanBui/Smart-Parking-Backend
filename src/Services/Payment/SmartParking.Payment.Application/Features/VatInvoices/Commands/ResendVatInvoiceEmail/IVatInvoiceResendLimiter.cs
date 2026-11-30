using System.Collections.Concurrent;

namespace SmartParking.Payment.Application.Features.VatInvoices.Commands.ResendVatInvoiceEmail;

/// <summary>
/// Enforces a per-payment cooldown between consecutive VAT invoice email resend requests.
/// </summary>
public interface IVatInvoiceResendLimiter
{
    /// <summary>
    /// Evaluates whether a VAT invoice email resend is permitted for <paramref name="paymentId"/>
    /// and records the send timestamp when allowed.
    /// </summary>
    /// <param name="paymentId">The payment transaction identifier.</param>
    /// <returns>
    /// A tuple containing <c>Allowed</c> (<c>true</c> if permitted) and <c>RetryAfterSeconds</c>
    /// (remaining cooldown seconds when blocked, or <c>0</c> when allowed).
    /// </returns>
    (bool Allowed, int RetryAfterSeconds) TryAcquire(Guid paymentId);
}

/// <summary>
/// Thread-safe in-memory implementation of <see cref="IVatInvoiceResendLimiter"/> using a 60-second per-payment cooldown.
/// </summary>
public sealed class InMemoryVatInvoiceResendLimiter : IVatInvoiceResendLimiter
{
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);
    private readonly ConcurrentDictionary<Guid, DateTime> _lastSentUtc = new();
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="InMemoryVatInvoiceResendLimiter"/>.
    /// </summary>
    /// <param name="timeProvider">Optional time provider; defaults to <see cref="TimeProvider.System"/>.</param>
    public InMemoryVatInvoiceResendLimiter(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public (bool Allowed, int RetryAfterSeconds) TryAcquire(Guid paymentId)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        while (true)
        {
            if (!_lastSentUtc.TryGetValue(paymentId, out var lastSent))
            {
                if (_lastSentUtc.TryAdd(paymentId, now))
                {
                    return (true, 0);
                }

                continue;
            }

            var elapsed = now - lastSent;
            if (elapsed < Cooldown)
            {
                var remaining = (int)Math.Ceiling((Cooldown - elapsed).TotalSeconds);
                return (false, Math.Max(1, remaining));
            }

            if (_lastSentUtc.TryUpdate(paymentId, now, lastSent))
            {
                return (true, 0);
            }
        }
    }
}
