namespace SmartParking.Identity.Application.Features.Auth.Commands.Login;

public record UserDto(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    string? AvatarUrl = null
);

public record LoginResult(
    string AccessToken,
    string RefreshToken,
    string TokenType,
    int ExpiresIn,
    UserDto User
);
