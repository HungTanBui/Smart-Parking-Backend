namespace SmartParking.Identity.API.DTOs;

public record UpdateProfileRequest(
    string? FullName,
    string? PhoneNumber,
    string? AvatarUrl
);

public record ChangePasswordRequest(
    string OldPassword,
    string NewPassword
);
