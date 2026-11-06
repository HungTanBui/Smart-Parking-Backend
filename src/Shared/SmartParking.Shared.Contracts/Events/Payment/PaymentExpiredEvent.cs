namespace SmartParking.Shared.Contracts.Events.Payment;

/// <summary>
/// Integration event published when a payment transaction expires before completion.
/// </summary>
public record PaymentExpiredEvent(
    Guid PaymentId,
    string TransactionReference,
    string? OrderReferenceId,
    DateTime ExpiredAtUtc);

