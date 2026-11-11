namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// The latest payment status for a reservation from Payment Service.
/// </summary>
/// <param name="Status">Payment status name (e.g., Pending, Completed, Failed).</param>
/// <param name="Amount">Amount paid in VND.</param>
/// <param name="PaidAt">When it was paid (UTC).</param>
public sealed record PaymentStatusInfo(string Status, long Amount, DateTime? PaidAt)
{
    /// <summary>
    /// Gets whether the payment has completed successfully.
    /// </summary>
    public bool IsCompleted => string.Equals(Status, "Completed", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Client contract for querying payment status from Payment Service.
/// </summary>
public interface IPaymentStatusClient
{
    /// <summary>
    /// Retrieves the latest payment record for a reservation.
    /// </summary>
    /// <param name="reservationId">Reservation identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment status info or null if no payment exists.</returns>
    Task<PaymentStatusInfo?> GetLatestForReservationAsync(Guid reservationId, CancellationToken cancellationToken = default);
}
