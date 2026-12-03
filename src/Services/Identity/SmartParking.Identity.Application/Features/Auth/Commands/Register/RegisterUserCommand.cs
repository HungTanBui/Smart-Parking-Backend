using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Register;

/// <summary>
/// Command registering a new user account with initial credentials and requesting email verification.
/// </summary>
/// <param name="Email">Registration email address.</param>
/// <param name="FullName">Full name of the user.</param>
/// <param name="Password">Account password.</param>
/// <param name="ConfirmPassword">Password confirmation matching the password.</param>
public record RegisterUserCommand(
    string Email,
    string FullName,
    string Password,
    string ConfirmPassword
) : IRequest<RegisterUserResult>, ITransactionalCommand;
