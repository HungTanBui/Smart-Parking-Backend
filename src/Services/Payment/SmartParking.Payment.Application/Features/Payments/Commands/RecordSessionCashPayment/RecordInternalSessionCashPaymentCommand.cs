using MediatR;

namespace SmartParking.Payment.Application.Features.Payments.Commands.RecordSessionCashPayment;

/// <summary>
/// Internal command triggered after a vehicle check-out completes to record the session parking fee
/// as a completed cash or wallet transaction in the Payment ledger for lot revenue accounting.
/// </summary>
/// <param name="SessionId">Completed parking session identifier.</param>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="Amount">Total parking fee in VND.</param>
/// <param name="StaffUserId">Check-out staff identifier, if recorded by an operator.</param>
/// <param name="OwnerUserId">Registered vehicle owner identifier, if known.</param>
/// <param name="LicensePlate">Vehicle license plate shown in order description.</param>
/// <param name="PaidAtUtc">Check-out completion UTC timestamp.</param>
/// <param name="TryWallet">Whether Session verified active vehicle consent for the owner.</param>
public sealed record RecordInternalSessionCashPaymentCommand(
    Guid SessionId,
    Guid ParkingLotId,
    decimal Amount,
    Guid? StaffUserId = null,
    Guid? OwnerUserId = null,
    string? LicensePlate = null,
    DateTime? PaidAtUtc = null,
    bool TryWallet = false) : IRequest<RecordInternalSessionCashPaymentResult>;

/// <summary>
/// Result returned after recording or deduplicating an internal session fee transaction.
/// </summary>
/// <param name="PaymentId">Persisted or existing payment transaction identifier.</param>
/// <param name="TransactionReference">Unique transaction reference.</param>
/// <param name="AlreadyRecorded"><c>true</c> when a completed session fee payment already existed.</param>
/// <param name="PaidWithWallet">Whether the recorded payment was made with SPACEIN wallet.</param>
public sealed record RecordInternalSessionCashPaymentResult(
    Guid PaymentId,
    string TransactionReference,
    bool AlreadyRecorded,
    bool PaidWithWallet = false);
