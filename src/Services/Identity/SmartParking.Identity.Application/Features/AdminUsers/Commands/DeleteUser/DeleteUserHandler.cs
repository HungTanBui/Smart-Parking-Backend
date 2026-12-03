using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.DeleteUser;

/// <summary>
/// Handler responsible for deleting user accounts with self-deletion safeguard and session revocation.
/// </summary>
public class DeleteUserHandler : IRequestHandler<DeleteUserCommand>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionService _userSessionService;
    private readonly IAuditTrail? _auditTrail;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteUserHandler"/> class with user repository and session service.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="userSessionService">Service managing distributed user sessions.</param>
    public DeleteUserHandler(
        IUserRepository userRepository,
        IUserSessionService userSessionService,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _userRepository = userRepository;
        _userSessionService = userSessionService;
    }

    /// <summary>
    /// Handles the user deletion command by enforcing safeguards, revoking active sessions, and deleting the user record.
    /// </summary>
    /// <param name="request">The delete user command containing target user identifier and executor ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the asynchronous delete operation.</returns>
    public async Task Handle(DeleteUserCommand request, CancellationToken cancellationToken)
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

        // Safeguard: Do not allow current logged-in admin to delete themselves
        if (request.CurrentAdminId.HasValue && user.UserId == request.CurrentAdminId.Value)
        {
            throw new ForbiddenException(ErrorCodes.SelfActionForbidden, ErrorCodes.MSG_SELF_DELETION_FORBIDDEN);
        }

        await _userSessionService.RevokeSessionAsync(user.UserId, cancellationToken);

        user.SoftDelete();
        _userRepository.Update(user);
        _auditTrail?.Record(new AuditEntry(AuditModules.Identity, AuditActions.UserDeactivate, "User", user.UserId.ToString())
        {
            Reason = request.Reason,
            Before = new { deleted = false, email = PiiMask.Email(user.Email) },
            After = new { deleted = true }
        });
        await _userRepository.SaveChangesAsync(cancellationToken);
    }
}
