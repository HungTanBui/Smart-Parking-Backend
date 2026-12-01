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
/// Tra cứu thông tin cơ bản của người dùng qua số điện thoại để hỗ trợ chuyển tiền ví nội bộ.
/// </summary>
public record GetUserByPhoneQuery(string PhoneNumber) : IRequest<UserBasicInfo?>;

/// <summary>
/// Tra cứu thông tin cơ bản của người dùng qua email để hỗ trợ chia sẻ quyền sử dụng phương tiện (BR-VEH-03).
/// </summary>
public record GetUserByEmailQuery(string Email) : IRequest<UserBasicInfo?>;

/// <summary>
/// Minimal user profile. <see cref="IsActive"/> is false for a locked account; <see cref="Role"/> lets callers
/// check the account kind (for example that only Staff are assigned to a lot).
/// </summary>
public sealed record UserBasicInfo(
    Guid UserId,
    string FullName,
    string? PhoneNumber,
    bool IsActive,
    string Role,
    string Email,
    DateTime? CreatedAt = null,
    string? AvatarUrl = null);

public class GetUserBasicInfoHandler : IRequestHandler<GetUserBasicInfoQuery, UserBasicInfo?>
{
    private readonly IUserRepository _userRepository;

    public GetUserBasicInfoHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Returns the user's minimal profile including account creation timestamp and avatar URL, or null when no user has this id.
    /// </summary>
    /// <param name="request">The query containing the target user identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching user basic info, or null if not found.</returns>
    public async Task<UserBasicInfo?> Handle(GetUserBasicInfoQuery request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        return user == null
            ? null
            : new UserBasicInfo(user.UserId, user.FullName, user.PhoneNumber, user.Status, RoleName(user.RoleId), user.Email, user.CreatedAt, user.AvatarUrl);
    }

    internal static string RoleName(int roleId) => roleId switch
    {
        Roles.AdminId => Roles.Admin,
        Roles.ManagerId => Roles.Manager,
        Roles.StaffId => Roles.Staff,
        _ => Roles.User
    };
}

public class GetUserByPhoneHandler : IRequestHandler<GetUserByPhoneQuery, UserBasicInfo?>
{
    private readonly IUserRepository _userRepository;

    public GetUserByPhoneHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Retrieves basic user info by phone number including creation timestamp and avatar URL.
    /// </summary>
    /// <param name="request">The query containing the phone number.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching user basic info, or null if not found.</returns>
    public async Task<UserBasicInfo?> Handle(GetUserByPhoneQuery request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByPhoneNumberAsync(request.PhoneNumber, cancellationToken);
        return user == null
            ? null
            : new UserBasicInfo(user.UserId, user.FullName, user.PhoneNumber, user.Status, GetUserBasicInfoHandler.RoleName(user.RoleId), user.Email, user.CreatedAt, user.AvatarUrl);
    }
}

/// <summary>
/// Handles retrieving basic user info by email for vehicle access sharing.
/// </summary>
public class GetUserByEmailHandler : IRequestHandler<GetUserByEmailQuery, UserBasicInfo?>
{
    private readonly IUserRepository _userRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetUserByEmailHandler"/>.
    /// </summary>
    /// <param name="userRepository">The user repository.</param>
    public GetUserByEmailHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// Executes the user lookup by email.
    /// </summary>
    /// <param name="request">The query containing the email.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>User basic info, or null if not found.</returns>
    public async Task<UserBasicInfo?> Handle(GetUserByEmailQuery request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email, cancellationToken);
        return user == null
            ? null
            : new UserBasicInfo(user.UserId, user.FullName, user.PhoneNumber, user.Status, GetUserBasicInfoHandler.RoleName(user.RoleId), user.Email, user.CreatedAt, user.AvatarUrl);
    }
}
