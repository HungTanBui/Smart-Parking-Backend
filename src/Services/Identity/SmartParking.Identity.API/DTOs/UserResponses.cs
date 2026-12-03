namespace SmartParking.Identity.API.DTOs;

public record UserProfileResponse(
    string Email,
    string FullName,
    string? PhoneNumber,
    string RoleName,
    string? AvatarUrl,
    DateTime? PasswordLastChanged = null,
    bool IsVneidVerified = false
);

/// <summary>
/// Slim response returned when an administrator or manager updates a staff member's profile.
/// </summary>
/// <param name="UserId">The unique identifier of the updated staff member.</param>
public record StaffProfileResponse(Guid UserId);
