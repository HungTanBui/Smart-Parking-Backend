using MediatR;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;

namespace SmartParking.Identity.Application.Features.Auth.Commands.RefreshToken;

public record RefreshTokenCommand(
    string RefreshToken,
    string? IpAddress = null,
    string? DeviceInfo = null
) : IRequest<LoginResult>;
