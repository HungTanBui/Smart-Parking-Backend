using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.DeleteUser;

/// <summary>
/// Command deleting a user account permanently from the system and revoking active sessions.
/// </summary>
/// <param name="UserId">Target user identifier (GUID or email address).</param>
/// <param name="CurrentAdminId">Identifier of the executing administrator (for self-deletion safeguard).</param>
/// <param name="Reason">Why the account is deleted (5–500 characters), stored in the audit log.</param>
public record DeleteUserCommand(
    string UserId,
    Guid? CurrentAdminId = null,
    string? Reason = null
) : IRequest, ITransactionalCommand;
