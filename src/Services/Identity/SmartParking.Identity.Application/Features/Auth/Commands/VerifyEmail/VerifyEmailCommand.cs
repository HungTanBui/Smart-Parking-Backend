using MediatR;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;

public record VerifyEmailCommand(string Email, string Code) : IRequest<bool>;
