namespace SmartParking.Shared.Contracts.Events.Payment;

/// <summary>
/// Integration event published when a payment transaction is canceled (e.g., persistent network failure after max retries).
/// </summary>
public record PaymentCancelledEvent(
    Guid PaymentId,
    string TransactionReference,
    string? OrderReferenceId,
    string Reason,
    DateTime CancelledAtUtc);

