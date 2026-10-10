using MediatR;
using SmartParking.Identity.Application.Common.Helpers;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

public class UpdateProfileHandler : IRequestHandler<UpdateProfileCommand, UserProfileResult>
{
    private readonly IUserRepository _userRepository;

    public UpdateProfileHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    public async Task<UserProfileResult> Handle(UpdateProfileCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user == null)
        {
            throw new KeyNotFoundException("User not found.");
        }

        user.UpdateProfile(request.FullName, request.PhoneNumber, request.AvatarUrl);

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        var maskedEmail = EmailMasker.Mask(user.Email);
        var roleName = user.Role?.RoleName ?? "User";

        return new UserProfileResult(
            user.UserId,
            maskedEmail,
            user.FullName,
            user.PhoneNumber,
            roleName,
            user.AvatarUrl
        );
    }
}
