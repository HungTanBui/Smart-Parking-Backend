namespace SmartParking.Vehicle.Application.Interfaces;

/// <summary>
/// Basic user information retrieved from Identity service.
/// </summary>
/// <param name="UserId">User unique identifier.</param>
/// <param name="Email">Email address.</param>
/// <param name="FullName">Full name.</param>
/// <param name="PhoneNumber">Phone number if available.</param>
/// <param name="IsActive">Whether the account is active.</param>
/// <param name="Role">System role name (Admin, Manager, Staff, User).</param>
public record UserLookupResult(Guid UserId, string Email, string FullName, string? PhoneNumber, bool IsActive, string Role = "User");

/// <summary>
/// Service interface for looking up users in the Identity system (BR-VEH-03).
/// </summary>
public interface IUserLookupService
{
    /// <summary>
    /// Looks up a registered user by email address.
    /// </summary>
    /// <param name="email">The email to search.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The user details, or null if not found.</returns>
    Task<UserLookupResult?> FindUserByEmailAsync(string email, CancellationToken ct = default);

    /// <summary>
    /// Looks up a registered user by user ID.
    /// </summary>
    /// <param name="userId">The user ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The user details, or null if not found.</returns>
    Task<UserLookupResult?> FindUserByIdAsync(Guid userId, CancellationToken ct = default);
}

