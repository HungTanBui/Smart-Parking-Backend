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
