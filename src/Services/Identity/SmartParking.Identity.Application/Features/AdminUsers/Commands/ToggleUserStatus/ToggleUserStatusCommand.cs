using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;

/// <summary>
/// Command toggling the active status of a user account and revoking sessions if deactivated.
/// </summary>
/// <param name="UserId">Target user identifier (GUID or email address).</param>
/// <param name="IsActive">The new active status (true to activate, false to deactivate).</param>
/// <param name="CurrentAdminId">Identifier of the executing administrator (for self-deactivation safeguard).</param>
public record ToggleUserStatusCommand(
    string UserId,
    bool IsActive,
    Guid? CurrentAdminId = null
) : IRequest<ManagedUserDto>, ITransactionalCommand;
