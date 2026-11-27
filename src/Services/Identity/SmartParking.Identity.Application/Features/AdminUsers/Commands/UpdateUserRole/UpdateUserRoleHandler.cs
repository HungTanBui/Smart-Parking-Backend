using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;

/// <summary>
/// Handler responsible for updating user roles with self-demotion safeguard and session revocation.
/// </summary>
public class UpdateUserRoleHandler : IRequestHandler<UpdateUserRoleCommand, ManagedUserDto>
{
    private readonly IUserRepository _userRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IUserSessionService? _userSessionService;
    private readonly IAuditTrail? _auditTrail;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateUserRoleHandler"/> class with repositories and session service.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="roleRepository">Repository for role data persistence.</param>
    /// <param name="userSessionService">Optional service managing user sessions.</param>
    public UpdateUserRoleHandler(
        IUserRepository userRepository,
        IRoleRepository roleRepository,
        IUserSessionService? userSessionService = null,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _userSessionService = userSessionService;
    }

    /// <summary>
    /// Handles updating a user's role, verifying self-demotion safeguards and revoking existing sessions.
    /// </summary>
    /// <param name="request">The update user role command specifying target user, new role, and executor ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The managed user details with updated role information.</returns>
    public async Task<ManagedUserDto> Handle(UpdateUserRoleCommand request, CancellationToken cancellationToken)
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
            throw new NotFoundException(ErrorCodes.UserNotFound, ErrorCodes.MSG_USER_NOT_FOUND);
        }

        var normalizedRole = request.Role.Trim().ToLowerInvariant();

        // Safeguard: Do not allow current logged-in admin to demote themselves
        if (request.CurrentAdminId.HasValue && user.UserId == request.CurrentAdminId.Value && normalizedRole != "admin")
        {
            throw new ForbiddenException(ErrorCodes.SelfActionForbidden, ErrorCodes.MSG_SELF_DEMOTION_FORBIDDEN);
        }

        var roleId = ResolveRoleId(normalizedRole);
        var role = await _roleRepository.GetByIdAsync(roleId, cancellationToken);
        if (role == null)
        {
            throw new NotFoundException(ErrorCodes.RoleNotFound, ErrorCodes.MSG_ROLE_NOT_FOUND);
        }

        var previousRole = user.Role?.RoleName?.ToLowerInvariant();
        user.AssignRole(roleId);
        _userRepository.Update(user);
        _auditTrail?.Record(new AuditEntry(AuditModules.Identity, AuditActions.UserRoleChange, "User", user.UserId.ToString())
        {
            Reason = request.Reason,
            Before = new { role = previousRole },
            After = new { role = role.RoleName.ToLowerInvariant() }
        });
        await _userRepository.SaveChangesAsync(cancellationToken);

        // Security requirement: Revoke any existing session so token with outdated role cannot be used
        if (_userSessionService != null)
        {
            await _userSessionService.RevokeSessionAsync(user.UserId, cancellationToken);
        }

        return new ManagedUserDto(
            user.UserId.ToString(),
            user.Email,
            user.FullName,
            user.PhoneNumber,
            role.RoleName.ToLowerInvariant(),
            user.Status,
            user.AvatarUrl,
            user.CreatedAt
        );
    }

    /// <summary>
    /// Resolves the integer role ID from the given role name string.
    /// </summary>
    /// <param name="roleName">The role name to resolve ("admin", "manager", "staff", "user").</param>
    /// <returns>The corresponding integer role ID.</returns>
    private static int ResolveRoleId(string roleName)
    {
        return roleName.Trim().ToLowerInvariant() switch
        {
            "admin" => Roles.AdminId,
            "manager" => Roles.ManagerId,
            "staff" => Roles.StaffId,
            _ => Roles.UserId
        };
    }
}
