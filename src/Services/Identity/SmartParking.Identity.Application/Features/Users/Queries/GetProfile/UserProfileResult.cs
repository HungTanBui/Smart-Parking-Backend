namespace SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

public record UserProfileResult(
    Guid UserId,
    string Email,
    string FullName,
    string? PhoneNumber,
    string RoleName,
    string? AvatarUrl,
    DateTime? PasswordLastChanged = null,
    bool IsVneidVerified = false
)
{
    public Guid Id => UserId;
    public string Role => RoleName;
}
