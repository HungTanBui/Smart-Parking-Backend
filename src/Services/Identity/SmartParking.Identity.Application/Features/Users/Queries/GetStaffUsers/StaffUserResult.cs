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
    bool Status,
    string RoleName,
    DateTime CreatedAt,
    CurrentAssignmentDto? CurrentAssignment = null
);

public sealed record PagedStaffResultDto(
    IReadOnlyList<StaffUserResult> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);
