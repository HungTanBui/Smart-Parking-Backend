using MediatR;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetUserBasicInfo;

/// <summary>
/// Every Staff account that is not locked, as minimal profiles, sorted by name (gRPC ListActiveStaff).
/// Reads the users table only: the admin staff list also asks Parking for assignments, and Parking is the
/// caller here, so reusing it would make the two services call each other.
/// </summary>
public record ListActiveStaffQuery : IRequest<IReadOnlyList<UserBasicInfo>>;

public class ListActiveStaffHandler : IRequestHandler<ListActiveStaffQuery, IReadOnlyList<UserBasicInfo>>
{
    private readonly IUserRepository _userRepository;

    public ListActiveStaffHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>Returns active Staff accounts sorted by name.</summary>
    public async Task<IReadOnlyList<UserBasicInfo>> Handle(ListActiveStaffQuery request, CancellationToken cancellationToken)
    {
        var users = await _userRepository.GetAllAsync(cancellationToken);
        return users
            .Where(u => u.RoleId == Roles.StaffId && u.Status)
            .OrderBy(u => u.FullName)
            .Select(u => new UserBasicInfo(u.UserId, u.FullName, u.PhoneNumber, u.Status, Roles.Staff, u.Email))
            .ToList();
    }
}
