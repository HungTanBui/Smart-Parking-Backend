using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;

/// <summary>
/// Command verifying an unverified user email using an OTP code sent via email.
/// </summary>
/// <param name="Email">The user's registered email address to verify.</param>
/// <param name="Code">The 6-digit verification code.</param>
public record VerifyEmailCommand(string Email, string Code) : IRequest<bool>, ITransactionalCommand;
