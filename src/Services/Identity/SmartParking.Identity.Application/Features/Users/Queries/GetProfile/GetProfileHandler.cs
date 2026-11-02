using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Helpers;
using SmartParking.Identity.Domain.Interfaces;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

/// <summary>
/// Handler retrieving user profile information with masked email and role names.
/// </summary>
public class GetProfileHandler : IRequestHandler<GetProfileQuery, UserProfileResult>
{
    private readonly IUserRepository _userRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetProfileHandler"/> class with the user repository.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    public GetProfileHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Handles retrieving the user profile by user identifier.
    /// </summary>
    /// <param name="request">The get profile query containing the user ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The user profile result with masked email.</returns>
    public async Task<UserProfileResult> Handle(GetProfileQuery request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user == null)
        {
            throw new NotFoundException(ErrorCodes.UserNotFound, AuthMessages.UserNotFound);
        }

        var maskedEmail = EmailMasker.Mask(user.Email);
        var roleName = user.Role?.RoleName ?? "User";

        return new UserProfileResult(
            user.UserId,
            maskedEmail,
            user.FullName,
            user.PhoneNumber,
            roleName,
            user.AvatarUrl,
            user.PasswordLastChanged,
            user.IsVneidVerified
        );
    }
}
