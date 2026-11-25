using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword;

/// <summary>
/// Command resetting a user's password using a verified single-use OTP code.
/// </summary>
/// <param name="Email">The user's registered email address.</param>
/// <param name="Code">The 6-digit verification code received via email.</param>
/// <param name="NewPassword">The desired new password.</param>
/// <param name="ConfirmPassword">The confirmation matching the new password.</param>
public record ResetPasswordCommand(
    string Email,
    string Code,
    string NewPassword,
    string ConfirmPassword
) : IRequest<bool>, ITransactionalCommand;
