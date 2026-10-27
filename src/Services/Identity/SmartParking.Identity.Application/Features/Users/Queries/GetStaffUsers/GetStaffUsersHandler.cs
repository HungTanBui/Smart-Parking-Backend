using MediatR;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;

public class GetStaffUsersHandler : IRequestHandler<GetStaffUsersQuery, IReadOnlyList<StaffUserResult>>
{
    private readonly IUserRepository _userRepository;

    public GetStaffUsersHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Handles the query to retrieve all active users belonging to the Staff role.
    /// </summary>
    /// <param name="request">The query request object.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of staff user details.</returns>
    public async Task<IReadOnlyList<StaffUserResult>> Handle(GetStaffUsersQuery request, CancellationToken cancellationToken)
    {
        var users = await _userRepository.GetAllAsync(cancellationToken);

        return users
            .Where(u => u.RoleId == Roles.StaffId || string.Equals(u.Role?.RoleName, Roles.Staff, StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.FullName)
            .Select(u => new StaffUserResult(
                u.UserId,
                u.Email,
                u.FullName,
                u.PhoneNumber,
                u.AvatarUrl,
                u.Status,
                u.Role?.RoleName ?? Roles.Staff,
                u.CreatedAt
            ))
            .ToList();
    }
}
