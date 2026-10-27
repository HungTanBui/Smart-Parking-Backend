using MediatR;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;

public record GetStaffUsersQuery() : IRequest<IReadOnlyList<StaffUserResult>>;
