using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;

/// <summary>
/// Command creating or seeding a user account with a designated role and initial activation status.
/// </summary>
/// <param name="FullName">Full name of the user.</param>
/// <param name="Email">Login email address.</param>
/// <param name="PhoneNumber">Optional contact phone number.</param>
/// <param name="Password">Initial raw password; required and must meet the registration strength rules (BR-REG-01).</param>
/// <param name="Role">Target system role ("admin", "manager", "staff", "user").</param>
/// <param name="IsActive">Initial activation status (defaults to true).</param>
public record CreateUserCommand(
    string FullName,
    string Email,
    string? PhoneNumber,
    string? Password,
    string Role,
    bool IsActive = true
) : IRequest<ManagedUserDto>, ITransactionalCommand;
