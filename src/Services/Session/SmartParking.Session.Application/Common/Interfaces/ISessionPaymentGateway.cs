namespace SmartParking.Session.Application.Common.Interfaces;

/// <summary>
/// Outcome of notifying Payment Service to record a completed session fee in the lot revenue ledger.
/// </summary>
/// <param name="Success">Whether the fee payment is now recorded (or was already recorded previously).</param>
/// <param name="IsTransientFailure">Whether failure is transient and safe to retry from the check-out outbox.</param>
/// <param name="AlreadyRecorded">Whether Payment Service reported an existing completed payment for the session.</param>
/// <param name="Message">Diagnostic message when recording failed.</param>
public sealed record SessionPaymentRecordResult(
    bool Success,
    bool IsTransientFailure,
    bool AlreadyRecorded = false,
    string? Message = null)
{
    /// <summary>
    /// Creates a successful session payment recording result.
    /// </summary>
    /// <param name="alreadyRecorded">Whether the transaction had already been recorded idempotently.</param>
    /// <returns>Successful <see cref="SessionPaymentRecordResult"/>.</returns>
    public static SessionPaymentRecordResult Recorded(bool alreadyRecorded = false) =>
        new(true, false, alreadyRecorded, null);

    /// <summary>
    /// Creates a transient failure result eligible for background outbox retry.
    /// </summary>
    /// <param name="message">Failure detail message.</param>
    /// <returns>Transient failure <see cref="SessionPaymentRecordResult"/>.</returns>
    public static SessionPaymentRecordResult TransientFailure(string? message) =>
        new(false, true, false, message);

    /// <summary>
    /// Creates a non-transient failure result that should not be retried indefinitely.
    /// </summary>
    /// <param name="message">Failure detail message.</param>
    /// <returns>Non-transient failure <see cref="SessionPaymentRecordResult"/>.</returns>
    public static SessionPaymentRecordResult NonTransientFailure(string? message) =>
        new(false, false, false, message);
}

/// <summary>
/// Internal Payment Service gateway used by Session Service to record non-zero session fees upon check-out.
/// </summary>
public interface ISessionPaymentGateway
{
    /// <summary>
    /// Records the parking fee for a completed session into Payment Service without throwing on transient errors.
    /// </summary>
    /// <param name="sessionId">Completed parking session identifier.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="amountVnd">Final charged fee in VND.</param>
    /// <param name="staffUserId">Check-out staff identifier, if known.</param>
    /// <param name="ownerUserId">Registered vehicle owner identifier, if known.</param>
    /// <param name="licensePlate">Vehicle license plate.</param>
    /// <param name="paidAtUtc">Check-out UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Structured recording outcome for synchronous tracking or outbox retry.</returns>
    Task<SessionPaymentRecordResult> RecordSessionCashPaymentSafeAsync(
        Guid sessionId,
        Guid parkingLotId,
        long amountVnd,
        Guid? staffUserId,
        Guid? ownerUserId,
        string? licensePlate,
        DateTime paidAtUtc,
        CancellationToken cancellationToken = default);
}
