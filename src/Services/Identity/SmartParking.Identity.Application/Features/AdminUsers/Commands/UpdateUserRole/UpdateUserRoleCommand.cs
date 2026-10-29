using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;

/// <summary>
/// Command updating a user account's assigned system role and revoking existing sessions.
/// </summary>
/// <param name="UserId">Target user identifier (GUID or email address).</param>
/// <param name="Role">New role name to assign ("admin", "manager", "staff", "user").</param>
/// <param name="CurrentAdminId">Identifier of the executing administrator (for self-demotion safeguard).</param>
public record UpdateUserRoleCommand(
    string UserId,
    string Role,
    Guid? CurrentAdminId = null
) : IRequest<ManagedUserDto>, ITransactionalCommand;
