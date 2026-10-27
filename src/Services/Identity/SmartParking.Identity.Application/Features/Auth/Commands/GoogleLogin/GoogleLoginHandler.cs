using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.GoogleLogin;

public class GoogleLoginHandler : IRequestHandler<GoogleLoginCommand, LoginResult>
{
    private readonly IGoogleTokenValidator _googleTokenValidator;
    private readonly IUserRepository _userRepository;
    private readonly IAuthTokenIssuer _authTokenIssuer;

    public GoogleLoginHandler(
        IGoogleTokenValidator googleTokenValidator,
        IUserRepository userRepository,
        IAuthTokenIssuer authTokenIssuer)
    {
        _googleTokenValidator = googleTokenValidator;
        _userRepository = userRepository;
        _authTokenIssuer = authTokenIssuer;
    }

    public async Task<LoginResult> Handle(GoogleLoginCommand request, CancellationToken cancellationToken)
    {
        var googleUser = await _googleTokenValidator.ValidateAsync(request.IdToken, cancellationToken);

        if (!googleUser.EmailVerified)
        {
            throw new InvalidOperationException(AuthMessages.GoogleEmailNotVerified);
        }

        var normalizedEmail = googleUser.Email.Trim().ToLowerInvariant();
        var fullName = string.IsNullOrWhiteSpace(googleUser.Name)
            ? normalizedEmail.Split('@')[0]
            : googleUser.Name.Trim();
        var avatarUrl = string.IsNullOrWhiteSpace(googleUser.Picture) ? null : googleUser.Picture.Trim();

        // Identify by Google "sub" first; email can change on Google's side
        var user = await _userRepository.GetByGoogleSubjectAsync(googleUser.Subject, cancellationToken);

        if (user != null)
        {
            if (user.Status && string.IsNullOrWhiteSpace(user.AvatarUrl) && !string.IsNullOrWhiteSpace(avatarUrl))
            {
                user.UpdateProfile(null, null, avatarUrl);
                _userRepository.Update(user);
                await _userRepository.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

            if (user != null)
            {
                // Never link a deactivated account
                if (!user.Status)
                {
                    throw new InvalidOperationException(AuthMessages.AccountDeactivated);
                }

                // Auto-link existing account with the same email (Google has proven ownership of the email)
                user.LinkGoogle(googleUser.Subject);
                if (!user.IsEmailVerified)
                {
                    user.MarkEmailAsVerified();
                }

                // Only fill in profile fields that are still empty, keep what the user already set
                user.UpdateProfile(
                    string.IsNullOrWhiteSpace(user.FullName) ? fullName : null,
                    null,
                    string.IsNullOrWhiteSpace(user.AvatarUrl) ? avatarUrl : null);

                _userRepository.Update(user);
                await _userRepository.SaveChangesAsync(cancellationToken);
            }
            else
            {
                user = User.CreateFromGoogle(
                    email: normalizedEmail,
                    fullName: fullName,
                    avatarUrl: avatarUrl,
                    googleSubject: googleUser.Subject,
                    roleId: Roles.UserId);

                await _userRepository.AddAsync(user, cancellationToken);
                await _userRepository.SaveChangesAsync(cancellationToken);

                // Reload to populate the Role navigation for the token
                user = await _userRepository.GetByIdAsync(user.UserId, cancellationToken) ?? user;
            }
        }

        if (!user.Status)
        {
            throw new InvalidOperationException(AuthMessages.AccountDeactivated);
        }

        return await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
    }
}
