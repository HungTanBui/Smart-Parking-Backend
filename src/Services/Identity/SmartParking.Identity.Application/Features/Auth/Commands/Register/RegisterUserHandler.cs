using System.Security.Cryptography;
using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Register;

public class RegisterUserHandler : IRequestHandler<RegisterUserCommand, RegisterUserResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IEmailService _emailService;

    public RegisterUserHandler(
        IUserRepository userRepository,
        IRoleRepository roleRepository,
        IPasswordHasher passwordHasher,
        IEmailService emailService)
    {
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _passwordHasher = passwordHasher;
        _emailService = emailService;
    }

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

                existingUser.Update(request.FullName.Trim(), existingUser.PhoneNumber, existingUser.AvatarUrl);
                existingUser.ChangePassword(newHashedPassword);
                existingUser.SetVerificationCode(newVerificationCode, DateTime.UtcNow.AddMinutes(15));

                _userRepository.Update(existingUser);
                await _userRepository.SaveChangesAsync(cancellationToken);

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

            throw new InvalidOperationException(AuthMessages.EmailAlreadyInUse);
        }

        var userRole = await _roleRepository.GetByNameAsync(Roles.User, cancellationToken);
        if (userRole == null)
        {
            throw new InvalidOperationException(AuthMessages.DefaultRoleNotFound);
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

        // Set 6-digit verification code with 15 minutes expiration
        user.SetVerificationCode(verificationCode, DateTime.UtcNow.AddMinutes(15));

        await _userRepository.AddAsync(user, cancellationToken);
        await _userRepository.SaveChangesAsync(cancellationToken);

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
