using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.GoogleLogin;

/// <summary>
/// Handler authenticating users using Google ID tokens, supporting auto-provisioning and account linking.
/// </summary>
public class GoogleLoginHandler : IRequestHandler<GoogleLoginCommand, LoginResult>
{
    private readonly IGoogleTokenValidator _googleTokenValidator;
    private readonly IUserRepository _userRepository;
    private readonly IAuthTokenIssuer _authTokenIssuer;

    /// <summary>
    /// Initializes a new instance of the <see cref="GoogleLoginHandler"/> class with token validator, repository, and token issuer.
    /// </summary>
    /// <param name="googleTokenValidator">Service for validating Google OAuth ID tokens.</param>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="authTokenIssuer">Service issuing application JWT tokens.</param>
    public GoogleLoginHandler(
        IGoogleTokenValidator googleTokenValidator,
        IUserRepository userRepository,
        IAuthTokenIssuer authTokenIssuer)
    {
        _googleTokenValidator = googleTokenValidator;
        _userRepository = userRepository;
        _authTokenIssuer = authTokenIssuer;
    }

    /// <summary>
    /// Handles Google sign-in by validating token claims, linking existing accounts or creating new users, and issuing JWT tokens.
    /// </summary>
    /// <param name="request">The Google login command containing ID token and client metadata.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A login result containing authentication tokens and user details.</returns>
    public async Task<LoginResult> Handle(GoogleLoginCommand request, CancellationToken cancellationToken)
    {
        var googleUser = await _googleTokenValidator.ValidateAsync(request.IdToken, cancellationToken);
        if (!googleUser.EmailVerified)
        {
            throw new BusinessRuleException(ErrorCodes.GoogleEmailNotVerified, AuthMessages.GoogleEmailNotVerified);
        }

        var user = await FindOrCreateGoogleUserAsync(googleUser, cancellationToken);
        if (!user.Status)
        {
            throw new ForbiddenException(ErrorCodes.AccountDeactivated, ErrorCodes.MSG_ACCOUNT_DEACTIVATED);
        }

        return await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
    }

    /// <summary>
    /// Locates an existing user by Google Subject or Email, or provisions a new user record.
    /// </summary>
    /// <param name="googleUser">Validated Google user info.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resolved or created user entity.</returns>
    private async Task<User> FindOrCreateGoogleUserAsync(GoogleUserInfo googleUser, CancellationToken cancellationToken)
    {
        var existingBySubject = await _userRepository.GetByGoogleSubjectAsync(googleUser.Subject, cancellationToken);
        if (existingBySubject is { IsDeleted: false })
        {
            await SyncExistingUserAvatarAsync(existingBySubject, googleUser.Picture, cancellationToken);
            return existingBySubject;
        }

        var normalizedEmail = googleUser.Email.Trim().ToLowerInvariant();
        var existingByEmail = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (existingByEmail != null)
        {
            return await LinkExistingUserAccountAsync(existingByEmail, googleUser, cancellationToken);
        }

        return await ProvisionNewGoogleUserAsync(googleUser, normalizedEmail, cancellationToken);
    }

    /// <summary>
    /// Synchronizes avatar URL from Google claims if the existing active user lacks an avatar.
    /// </summary>
    /// <param name="user">The existing user entity.</param>
    /// <param name="googlePicture">The avatar picture URL from Google.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task SyncExistingUserAvatarAsync(User user, string? googlePicture, CancellationToken cancellationToken)
    {
        var avatarUrl = string.IsNullOrWhiteSpace(googlePicture) ? null : googlePicture.Trim();
        if (user.Status && string.IsNullOrWhiteSpace(user.AvatarUrl) && !string.IsNullOrWhiteSpace(avatarUrl))
        {
            user.UpdateProfile(null, null, avatarUrl);
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Links an existing account with verified Google identity and updates missing profile information.
    /// </summary>
    /// <param name="user">The existing user entity found by email.</param>
    /// <param name="googleUser">The Google user info.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated user entity.</returns>
    private async Task<User> LinkExistingUserAccountAsync(User user, GoogleUserInfo googleUser, CancellationToken cancellationToken)
    {
        if (!user.Status)
        {
            throw new ForbiddenException(ErrorCodes.AccountDeactivated, ErrorCodes.MSG_ACCOUNT_DEACTIVATED);
        }

        user.LinkGoogle(googleUser.Subject);
        if (!user.IsEmailVerified)
        {
            user.MarkEmailAsVerified();
        }

        var fullName = ResolveFullName(googleUser);
        var avatarUrl = string.IsNullOrWhiteSpace(googleUser.Picture) ? null : googleUser.Picture.Trim();

        user.UpdateProfile(
            string.IsNullOrWhiteSpace(user.FullName) ? fullName : null,
            null,
            string.IsNullOrWhiteSpace(user.AvatarUrl) ? avatarUrl : null);

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        return user;
    }

    /// <summary>
    /// Provisions a brand new user entity from Google profile information.
    /// </summary>
    /// <param name="googleUser">The validated Google user info.</param>
    /// <param name="normalizedEmail">The normalized lowercase email.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly created and reloaded user entity.</returns>
    private async Task<User> ProvisionNewGoogleUserAsync(
        GoogleUserInfo googleUser,
        string normalizedEmail,
        CancellationToken cancellationToken)
    {
        var fullName = ResolveFullName(googleUser);
        var avatarUrl = string.IsNullOrWhiteSpace(googleUser.Picture) ? null : googleUser.Picture.Trim();

        var newUser = User.CreateFromGoogle(
            email: normalizedEmail,
            fullName: fullName,
            avatarUrl: avatarUrl,
            googleSubject: googleUser.Subject,
            roleId: Roles.UserId);

        await _userRepository.AddAsync(newUser, cancellationToken);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // Reload to ensure navigation properties such as Role are loaded for token claims
        return await _userRepository.GetByIdAsync(newUser.UserId, cancellationToken) ?? newUser;
    }

    /// <summary>
    /// Resolves the user's full name from Google claim data, falling back to email user part.
    /// </summary>
    /// <param name="googleUser">The Google user info.</param>
    /// <returns>The resolved full name.</returns>
    private static string ResolveFullName(GoogleUserInfo googleUser)
    {
        if (!string.IsNullOrWhiteSpace(googleUser.Name))
        {
            return googleUser.Name.Trim();
        }

        return googleUser.Email.Trim().Split('@')[0];
    }
}
