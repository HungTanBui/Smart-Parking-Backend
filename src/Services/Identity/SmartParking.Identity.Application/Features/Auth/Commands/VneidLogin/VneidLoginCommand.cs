using MediatR;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin;

/// <summary>
/// Either the authorization code from the VNeID callback, or (second call for a new user without email)
/// the ticket returned by the first call plus the email the user typed.
/// </summary>
public record VneidLoginCommand(
    string? Code,
    string? CodeVerifier,
    string? RedirectUri,
    string? Nonce,
    string? Ticket = null,
    string? Email = null,
    string? IpAddress = null,
    string? DeviceInfo = null
) : IRequest<VneidLoginResult>;

public record VneidLoginResult(LoginResult? Login, string? EmailTicket)
{
    public bool RequiresEmail => EmailTicket != null;
}
