namespace SmartParking.Identity.Application.Features.Auth.Commands.Login;

/// <summary>
/// Authenticated user summary returned inside a <see cref="LoginResult"/>.
/// </summary>
/// <param name="UserId">Unique identifier of the user.</param>
/// <param name="Email">Email address of the user.</param>
/// <param name="FullName">Display name of the user.</param>
/// <param name="Role">Assigned role name.</param>
public record UserDto(
    Guid UserId,
    string Email,
    string FullName,
    string Role
);

/// <summary>
/// Result of issuing an authenticated session.
/// </summary>
/// <param name="AccessToken">Signed JWT access token.</param>
/// <param name="RefreshToken">Opaque refresh token.</param>
/// <param name="User">Authenticated user details.</param>
public record LoginResult(
    string AccessToken,
    string RefreshToken,
    UserDto User
);
