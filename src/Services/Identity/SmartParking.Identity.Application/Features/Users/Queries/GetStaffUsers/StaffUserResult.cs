namespace SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;

public sealed record StaffUserResult(
    Guid UserId,
    string Email,
    string FullName,
    string? PhoneNumber,
    string? AvatarUrl,
    bool Status,
    string RoleName,
    DateTime CreatedAt
);
