namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// Basic contact profile of the customer who placed a reservation.
/// </summary>
/// <param name="UserId">Identity user identifier.</param>
/// <param name="FullName">Customer full name, if configured.</param>
/// <param name="PhoneNumber">Customer phone number, if configured.</param>
/// <param name="Email">Customer email address, if configured.</param>
public sealed record CustomerProfileInfo(
    Guid UserId,
    string? FullName,
    string? PhoneNumber,
    string? Email);

/// <summary>
/// Looks up customer contact details from Identity Service for reservation detail views.
/// </summary>
public interface ICustomerProfileClient
{
    /// <summary>
    /// Retrieves basic customer contact fields for the given user ID.
    /// Returns <c>null</c> when the user does not exist or Identity Service is unavailable.
    /// </summary>
    /// <param name="userId">Customer user identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Customer contact info or <c>null</c>.</returns>
    Task<CustomerProfileInfo?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
}
