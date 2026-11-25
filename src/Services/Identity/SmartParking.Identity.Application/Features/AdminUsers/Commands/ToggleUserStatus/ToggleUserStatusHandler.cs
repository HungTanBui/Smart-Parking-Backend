using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;

/// <summary>
/// Handler toggling activation status of a user account with self-deactivation safeguard and session revocation.
/// </summary>
public class ToggleUserStatusHandler : IRequestHandler<ToggleUserStatusCommand, ManagedUserDto>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionService _userSessionService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ToggleUserStatusHandler"/> class with user repository and session service.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="userSessionService">Service managing distributed user sessions.</param>
    public ToggleUserStatusHandler(
        IUserRepository userRepository,
        IUserSessionService userSessionService)
    {
        _userRepository = userRepository;
        _userSessionService = userSessionService;
    }

    /// <summary>
    /// Handles toggling the user active status, enforcing self-deactivation safeguards and revoking sessions if deactivated.
    /// </summary>
    /// <param name="request">The toggle user status command containing user ID, new status, and executor ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The managed user details with updated status.</returns>
    public async Task<ManagedUserDto> Handle(ToggleUserStatusCommand request, CancellationToken cancellationToken)
    {
        User? user = null;
        if (Guid.TryParse(request.UserId, out var guid))
        {
            user = await _userRepository.GetByIdAsync(guid, cancellationToken);
        }

        if (user == null)
        {
            user = await _userRepository.GetByEmailAsync(request.UserId, cancellationToken);
        }

        if (user == null)
        {
            throw new NotFoundException(ErrorCodes.UserNotFound, AuthMessages.UserNotFound);
        }

        // Safeguard: Do not allow current logged-in admin to deactivate themselves
        if (request.CurrentAdminId.HasValue && user.UserId == request.CurrentAdminId.Value && !request.IsActive)
        {
            throw new ForbiddenException(ErrorCodes.SelfActionForbidden, AdminUserMessages.SelfDeactivationForbidden);
        }

        user.SetStatus(request.IsActive);
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // If deactivated, revoke their current active session and refresh token immediately
        if (!request.IsActive)
        {
            await _userSessionService.RevokeSessionAsync(user.UserId, cancellationToken);
        }

        var roleName = user.Role?.RoleName ?? "user";

        return new ManagedUserDto(
            user.UserId.ToString(),
            user.Email,
            user.FullName,
            user.PhoneNumber,
            roleName.ToLowerInvariant(),
            user.Status,
            user.AvatarUrl,
            user.CreatedAt
        );
    }
}
