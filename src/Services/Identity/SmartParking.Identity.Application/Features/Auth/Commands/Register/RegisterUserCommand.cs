using MediatR;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Register;

public record RegisterUserCommand(
    string Email,
    string FullName,
    string Password,
    string ConfirmPassword
) : IRequest<RegisterUserResult>;
