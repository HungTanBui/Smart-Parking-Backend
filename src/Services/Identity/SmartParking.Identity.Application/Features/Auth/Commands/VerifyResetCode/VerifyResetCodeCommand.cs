using MediatR;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode;

public record VerifyResetCodeCommand(string Email, string Code) : IRequest<bool>;
