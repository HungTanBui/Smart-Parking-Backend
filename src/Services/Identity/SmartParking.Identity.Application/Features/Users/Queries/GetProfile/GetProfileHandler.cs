using MediatR;
using SmartParking.Identity.Application.Common.Helpers;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

public class GetProfileHandler : IRequestHandler<GetProfileQuery, UserProfileResult>
{
    private readonly IUserRepository _userRepository;

    public GetProfileHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    public async Task<UserProfileResult> Handle(GetProfileQuery request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user == null)
        {
            throw new KeyNotFoundException("User not found.");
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
