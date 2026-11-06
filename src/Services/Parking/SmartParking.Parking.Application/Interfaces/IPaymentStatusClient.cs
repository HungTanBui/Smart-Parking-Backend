namespace SmartParking.Parking.Application.Interfaces;

/// <summary>The latest payment Payment Service holds for one reservation (its OrderReferenceId).</summary>
/// <param name="Status">Payment status name, e.g. Pending, Completed, Failed.</param>
/// <param name="Amount">Amount in VND.</param>
/// <param name="PaidAt">When it was paid (UTC), if it was.</param>
public sealed record PaymentStatusInfo(string Status, long Amount, DateTime? PaidAt)
{
    public bool IsCompleted => string.Equals(Status, "Completed", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Asks Payment Service whether a reservation has been paid. Parking never trusts the browser for this:
/// a reservation is confirmed only after Payment says the transaction completed for the full amount.
/// </summary>
public interface IPaymentStatusClient
{
    /// <summary>The latest payment for the reservation, or null when there is none.</summary>
    /// <exception cref="Common.Exceptions.ServiceUnavailableException">Payment Service cannot be reached.</exception>
    Task<PaymentStatusInfo?> GetLatestForReservationAsync(Guid reservationId, CancellationToken cancellationToken);
}
