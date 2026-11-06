using MediatR;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetUserBasicInfo;

/// <summary>
/// Minimal profile of one user for other services (internal gRPC only), e.g. the staff names a lot owner sees.
/// Email is included because Notification needs the address to send notification emails.
/// </summary>
public record GetUserBasicInfoQuery(Guid UserId) : IRequest<UserBasicInfo?>;

/// <summary>
/// Minimal user profile. <see cref="IsActive"/> is false for a locked account; <see cref="Role"/> lets callers
/// check the account kind (for example that only Staff are assigned to a lot).
/// </summary>
public sealed record UserBasicInfo(Guid UserId, string FullName, string? PhoneNumber, bool IsActive, string Role, string Email);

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
        return user == null ? null : new UserBasicInfo(user.UserId, user.FullName, user.PhoneNumber, user.Status, RoleName(user.RoleId), user.Email);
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
