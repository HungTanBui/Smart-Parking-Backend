using MediatR;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

namespace SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;

public record UpdateProfileCommand(
    Guid UserId,
    string? FullName,
    string? PhoneNumber,
    string? AvatarUrl = null
) : IRequest<UserProfileResult>;
