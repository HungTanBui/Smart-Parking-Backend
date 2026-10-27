using MediatR;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

public record UpdateProfileCommand(
    Guid UserId,
    string? FullName,
    string? PhoneNumber,
    byte[]? AvatarData = null,
    bool RemoveAvatar = false,
    string? AvatarUrl = null,
    string? Email = null
) : IRequest<UserProfileResult>;
