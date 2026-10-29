using MediatR;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetUserBasicInfo;

/// <summary>
/// Minimal profile of one user for other services (gRPC), e.g. the staff names a lot owner sees.
/// Email is left out on purpose: callers only need to show who the person is and how to call them.
/// </summary>
public record GetUserBasicInfoQuery(Guid UserId) : IRequest<UserBasicInfo?>;

/// <summary>
/// Minimal user profile. <see cref="IsActive"/> is false for a locked account; <see cref="Role"/> lets callers
/// check the account kind (for example that only Staff are assigned to a lot).
/// </summary>
public sealed record UserBasicInfo(Guid UserId, string FullName, string? PhoneNumber, bool IsActive, string Role);

public class GetUserBasicInfoHandler : IRequestHandler<GetUserBasicInfoQuery, UserBasicInfo?>
{
    private readonly IUserRepository _userRepository;

    public GetUserBasicInfoHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>Returns the user's minimal profile, or null when no user has this id.</summary>
    public async Task<UserBasicInfo?> Handle(GetUserBasicInfoQuery request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        return user == null ? null : new UserBasicInfo(user.UserId, user.FullName, user.PhoneNumber, user.Status, RoleName(user.RoleId));
    }

    // Mapped from RoleId because GetByIdAsync does not always load the Role navigation.
    private static string RoleName(int roleId) => roleId switch
    {
        Roles.AdminId => Roles.Admin,
        Roles.ManagerId => Roles.Manager,
        Roles.StaffId => Roles.Staff,
        _ => Roles.User
    };
}
