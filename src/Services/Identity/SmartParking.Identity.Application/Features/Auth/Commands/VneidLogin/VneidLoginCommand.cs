using MediatR;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin;

/// <summary>
/// Step 1: the authorization code from the VNeID callback.
/// For a new user without email: step 2 sends the ticket + email (a 6-digit code is mailed),
/// step 3 sends the ticket + email + that code.
/// </summary>
public record VneidLoginCommand(
    string? Code,
    string? CodeVerifier,
    string? RedirectUri,
    string? Nonce,
    string? Ticket = null,
    string? Email = null,
    string? EmailCode = null,
    string? IpAddress = null,
    string? DeviceInfo = null
) : IRequest<VneidLoginResult>;

public record VneidLoginResult(LoginResult? Login, string? EmailTicket, bool EmailCodeSent = false, DateTimeOffset? TicketExpiresAt = null)
{
    public bool RequiresEmail => EmailTicket != null;
}
