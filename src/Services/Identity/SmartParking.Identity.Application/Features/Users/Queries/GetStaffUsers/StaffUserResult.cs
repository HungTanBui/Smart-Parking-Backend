namespace SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;

public sealed record CurrentAssignmentDto(
    Guid AssignmentId,
    Guid ParkingLotId,
    string LotName,
    string LotCode,
    DateTimeOffset AssignedFrom
);

public sealed record StaffUserResult(
    Guid UserId,
    string Email,
    string FullName,
    string? PhoneNumber,
    string? AvatarUrl,
    bool IsActive,
    string Role,
    DateTime CreatedAt,
    CurrentAssignmentDto? CurrentAssignment = null
)
{
    public Guid Id => UserId;
    public bool Status => IsActive;
    public string RoleName => Role;
}

public sealed record PagedStaffResultDto(
    IReadOnlyList<StaffUserResult> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);
