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
    string? Message = null,
    bool PaidWithWallet = false)
{
    /// <summary>
    /// Creates a successful session payment recording result.
    /// </summary>
    /// <param name="alreadyRecorded">Whether the transaction had already been recorded idempotently.</param>
    /// <param name="paidWithWallet">Whether the session fee was paid with SPACEIN wallet.</param>
    /// <returns>Successful <see cref="SessionPaymentRecordResult"/>.</returns>
    public static SessionPaymentRecordResult Recorded(bool alreadyRecorded = false, bool paidWithWallet = false) =>
        new(true, false, alreadyRecorded, null, paidWithWallet);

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

    /// <summary>Previews Auto-pay for a matched active session without charging the wallet.</summary>
    /// <param name="session">The active session matched by the exit image.</param>
    /// <param name="estimatedFeeVnd">Estimated remaining fee.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the vehicle and its owner's wallet are currently eligible.</returns>
    Task<bool> CanAutoPayEstimateAsync(Domain.Entities.ParkingSession session, long estimatedFeeVnd, CancellationToken cancellationToken);

    /// <summary>Checks whether the currently registered vehicle and owner authorize Auto-pay.</summary>
    /// <param name="session">The completed session which identifies the vehicle.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when current consent can be verified for this session.</returns>
    Task<bool> HasVehicleAutoPayConsentAsync(Domain.Entities.ParkingSession session, CancellationToken cancellationToken);

    /// <summary>Settles a registered session, checking the owner's current consent before requesting a debit.</summary>
    /// <param name="session">The completed session with its final fee.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The persisted payment outcome or a retryable failure.</returns>
    Task<SessionPaymentRecordResult> RecordRegisteredSessionPaymentAsync(
        Domain.Entities.ParkingSession session, CancellationToken cancellationToken);
}
