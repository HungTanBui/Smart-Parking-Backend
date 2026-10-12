using MediatR;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;

namespace SmartParking.Identity.Application.Features.Auth.Commands.GoogleLogin;

public record GoogleLoginCommand(
    string IdToken,
    string? IpAddress = null,
    string? DeviceInfo = null
) : IRequest<LoginResult>;
