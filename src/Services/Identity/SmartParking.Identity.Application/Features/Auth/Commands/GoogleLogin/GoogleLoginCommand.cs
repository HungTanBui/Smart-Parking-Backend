using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;

namespace SmartParking.Identity.Application.Features.Auth.Commands.GoogleLogin;

/// <summary>
/// Command authenticating a user via a Google OAuth ID token, with optional client telemetry.
/// </summary>
/// <param name="IdToken">The raw OpenID Connect identity token returned by Google authentication.</param>
/// <param name="IpAddress">Client IP address initiating the login request.</param>
/// <param name="DeviceInfo">Client user-agent or device metadata.</param>
public record GoogleLoginCommand(
    string IdToken,
    string? IpAddress = null,
    string? DeviceInfo = null
) : IRequest<LoginResult>, ITransactionalCommand;
