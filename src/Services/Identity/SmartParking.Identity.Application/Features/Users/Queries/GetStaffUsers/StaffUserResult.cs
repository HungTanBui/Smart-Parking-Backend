namespace SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;

/// <summary>
/// Staff user summary returned in the paginated staff directory.
/// </summary>
/// <param name="UserId">Unique identifier of the staff user.</param>
/// <param name="Email">Email address of the staff user.</param>
/// <param name="FullName">Full name of the staff user.</param>
/// <param name="PhoneNumber">Contact phone number, if any.</param>
/// <param name="AvatarUrl">Avatar image URL, if any.</param>
/// <param name="CreatedAt">Account creation timestamp (UTC).</param>
public sealed record StaffUserResult(
    Guid UserId,
    string Email,
    string FullName,
    string? PhoneNumber,
    string? AvatarUrl,
    DateTime CreatedAt
);

/// <summary>
/// Paginated result wrapper for staff user listings.
/// </summary>
/// <param name="Items">Staff user entries in the current page.</param>
/// <param name="Page">Current 1-based page number.</param>
/// <param name="PageSize">Maximum items per page.</param>
/// <param name="TotalCount">Total matching staff users across all pages.</param>
/// <param name="TotalPages">Total number of pages.</param>
public sealed record PagedStaffResultDto(
    IReadOnlyList<StaffUserResult> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);
