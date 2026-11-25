namespace SmartParking.Shared.Contracts.Events.Payment;

/// <summary>
/// Integration event published when a payment transaction transitions to Success/Completed.
/// Handled by Session, Parking, or Notification microservices.
/// </summary>
public record PaymentSucceededEvent(
    Guid PaymentId,
    string TransactionReference,
    string? OrderReferenceId,
    Guid? UserId,
    decimal Amount,
    string PaymentMethod,
    string PaymentType,
    DateTime PaidAtUtc);

