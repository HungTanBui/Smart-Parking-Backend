namespace SmartParking.Identity.API.DTOs;

public record UserResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    string? AvatarUrl = null
);

public record RegisterResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    bool IsEmailVerified
);

public record LoginResponse(
    string AccessToken,
    string RefreshToken,
    string TokenType,
    int ExpiresIn,
    UserResponse User
);
