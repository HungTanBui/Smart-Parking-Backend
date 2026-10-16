using MediatR;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Login;

public record LoginCommand(
    string Email,
    string Password,
    string? IpAddress = null,
    string? DeviceInfo = null
) : IRequest<LoginResult>;
