using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;

/// <summary>
/// Command changing an authenticated user's password, requiring verification of the existing password.
/// </summary>
/// <param name="UserId">Unique identifier of the user changing their password.</param>
/// <param name="OldPassword">The user's current password for verification.</param>
/// <param name="NewPassword">The new password to set.</param>
public record ChangePasswordCommand(
    Guid UserId,
    string OldPassword,
    string NewPassword
) : IRequest<bool>, ITransactionalCommand;
