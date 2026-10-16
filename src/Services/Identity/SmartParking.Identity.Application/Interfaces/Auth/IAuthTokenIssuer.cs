using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Domain.Entities;

namespace SmartParking.Identity.Application.Interfaces.Auth;

/// <summary>
/// Creates the single active session for a user and issues access + refresh tokens.
/// Shared by Login, GoogleLogin and RefreshToken so all flows stay identical.
/// </summary>
public interface IAuthTokenIssuer
{
    Task<LoginResult> IssueAsync(
        User user,
        string? ipAddress,
        string? deviceInfo,
        CancellationToken cancellationToken = default);
}
