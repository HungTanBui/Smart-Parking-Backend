using MediatR;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

public record GetProfileQuery(Guid UserId) : IRequest<UserProfileResult>;
