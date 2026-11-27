using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;

/// <summary>
/// Handler responsible for creating new user accounts by administrators.
/// </summary>
public class CreateUserHandler : IRequestHandler<CreateUserCommand, ManagedUserDto>
{
    private readonly IUserRepository _userRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreateUserHandler"/> class with necessary dependencies.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="roleRepository">Repository for role lookup.</param>
    /// <param name="passwordHasher">Service for secure password hashing.</param>
    public CreateUserHandler(
        IUserRepository userRepository,
        IRoleRepository roleRepository,
        IPasswordHasher passwordHasher)
    {
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// Handles the user creation command by validating email uniqueness, hashing password, and saving the new user entity.
    /// </summary>
    /// <param name="request">The create user command containing account details.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The newly created managed user details.</returns>
    public async Task<ManagedUserDto> Handle(CreateUserCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        if (await _userRepository.ExistsByEmailAsync(normalizedEmail, cancellationToken))
        {
            throw new ConflictException(ErrorCodes.EmailAlreadyInUse, ErrorCodes.MSG_EMAIL_ALREADY_IN_USE);
        }

        var roleId = ResolveRoleId(request.Role);
        var role = await _roleRepository.GetByIdAsync(roleId, cancellationToken);
        if (role == null)
        {
            throw new NotFoundException(ErrorCodes.RoleNotFound, ErrorCodes.MSG_ROLE_NOT_FOUND);
        }

        // The validator already requires it; checked again so the handler never falls back to a shared password
        if (string.IsNullOrWhiteSpace(request.Password))
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, AuthMessages.PasswordRequired, nameof(request.Password));
        }

        var passwordHash = _passwordHasher.Hash(request.Password.Trim());

        var user = User.CreateByAdmin(
            email: normalizedEmail,
            passwordHash: passwordHash,
            fullName: request.FullName,
            phoneNumber: request.PhoneNumber,
            roleId: roleId,
            isActive: request.IsActive
        );

        await _userRepository.AddAsync(user, cancellationToken);
        await _userRepository.SaveChangesAsync(cancellationToken);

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
    /// Resolves the role identifier from the given role name string.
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
