using System.Security.Cryptography;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Register;

/// <summary>
/// Handler registering new user accounts, generating email verification OTPs, and initiating asynchronous verification emails.
/// </summary>
public class RegisterUserHandler : IRequestHandler<RegisterUserCommand, RegisterUserResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IEmailService _emailService;
    private readonly IVerificationCodeService _verificationCodeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegisterUserHandler"/> class with repositories and mail services.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="roleRepository">Repository for user role management.</param>
    /// <param name="passwordHasher">Service for secure password hashing.</param>
    /// <param name="emailService">Service for sending email notifications.</param>
    /// <param name="verificationCodeService">Service managing verification OTP codes in Redis.</param>
    public RegisterUserHandler(
        IUserRepository userRepository,
        IRoleRepository roleRepository,
        IPasswordHasher passwordHasher,
        IEmailService emailService,
        IVerificationCodeService verificationCodeService)
    {
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _passwordHasher = passwordHasher;
        _emailService = emailService;
        _verificationCodeService = verificationCodeService;
    }

    /// <summary>
    /// Handles user registration, managing unverified re-registration, role assignment, OTP generation, and email dispatch.
    /// </summary>
    /// <param name="request">The register user command containing user profile and registration password.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A registration result DTO containing user identifier and verification status.</returns>
    public async Task<RegisterUserResult> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var existingUser = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (existingUser != null)
        {
            // If the user registered but has NOT verified their email yet, allow re-registration
            // by updating password/name, generating a new OTP code and resending email.
            if (!existingUser.IsEmailVerified)
            {
                var newVerificationCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
                var newHashedPassword = _passwordHasher.Hash(request.Password);

                existingUser.UpdateProfile(request.FullName.Trim(), existingUser.PhoneNumber, existingUser.AvatarUrl);
                existingUser.ChangePassword(newHashedPassword);

                _userRepository.Update(existingUser);
                await _userRepository.SaveChangesAsync(cancellationToken);

                // Save OTP code to Redis (15 mins TTL)
                await _verificationCodeService.SaveVerificationCodeAsync(
                    existingUser.Email,
                    newVerificationCode,
                    TimeSpan.FromMinutes(15),
                    cancellationToken);

                // Fire-and-forget email sending in background task without awaiting SMTP
                var userEmail = existingUser.Email;
                var userFullName = existingUser.FullName;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _emailService.SendVerificationEmailAsync(userEmail, userFullName, newVerificationCode, CancellationToken.None);
                    }
                    catch
                    {
                        // Any exception is logged within EmailService
                    }
                }, CancellationToken.None);

                return new RegisterUserResult(
                    existingUser.UserId,
                    existingUser.Email,
                    existingUser.FullName,
                    existingUser.Role?.RoleName ?? Roles.User,
                    existingUser.IsEmailVerified
                );
            }

            throw new ConflictException(ErrorCodes.EmailAlreadyInUse, ErrorCodes.MSG_EMAIL_ALREADY_IN_USE);
        }

        var userRole = await _roleRepository.GetByNameAsync(Roles.User, cancellationToken);
        if (userRole == null)
        {
            throw new InvalidOperationException(ErrorCodes.MSG_DEFAULT_ROLE_NOT_FOUND);
        }

        var hashedPassword = _passwordHasher.Hash(request.Password);

        // Generate a 6-digit numeric verification code
        var verificationCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        var user = User.Create(
            email: normalizedEmail,
            password: hashedPassword,
            fullName: request.FullName.Trim(),
            phoneNumber: null,
            roleId: userRole.RoleId
        );

        await _userRepository.AddAsync(user, cancellationToken);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // Save OTP code to Redis (15 mins TTL)
        await _verificationCodeService.SaveVerificationCodeAsync(
            user.Email,
            verificationCode,
            TimeSpan.FromMinutes(15),
            cancellationToken);

        // Fire-and-forget email sending in background task without awaiting SMTP
        var targetEmail = user.Email;
        var targetFullName = user.FullName;
        _ = Task.Run(async () =>
        {
            try
            {
                await _emailService.SendVerificationEmailAsync(targetEmail, targetFullName, verificationCode, CancellationToken.None);
            }
            catch
            {
                // Any exception is logged within EmailService
            }
        }, CancellationToken.None);

        return new RegisterUserResult(
            user.UserId,
            user.Email,
            user.FullName,
            userRole.RoleName,
            user.IsEmailVerified
        );
    }
}
