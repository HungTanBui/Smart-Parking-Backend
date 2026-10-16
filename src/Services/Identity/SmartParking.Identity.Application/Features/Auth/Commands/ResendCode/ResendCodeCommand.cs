using MediatR;

namespace SmartParking.Identity.Application.Features.Auth.Commands.ResendCode;

public record ResendCodeCommand(string Email) : IRequest<bool>;
