using MediatR;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;

/// <summary>
/// Handler retrieving all active users assigned the Staff role with pagination, filters, and current lot assignments.
/// </summary>
public class GetStaffUsersHandler : IRequestHandler<GetStaffUsersQuery, PagedStaffResultDto>
{
    private readonly IUserRepository _userRepository;
    private readonly IStaffAssignmentGrpcGateway _staffAssignmentGateway;

    private sealed class EmptyStaffAssignmentGateway : IStaffAssignmentGrpcGateway
    {
        public Task<IReadOnlyDictionary<Guid, StaffAssignmentSummary>> GetActiveAssignmentsAsync(
            IEnumerable<Guid>? staffUserIds = null,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, StaffAssignmentSummary> empty = new Dictionary<Guid, StaffAssignmentSummary>();
            return Task.FromResult(empty);
        }

        public Task<IReadOnlyList<StaffAssignmentSummary>> GetActiveAssignmentsForStaffAsync(
            Guid staffUserId,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<StaffAssignmentSummary> empty = [];
            return Task.FromResult(empty);
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="GetStaffUsersHandler"/> class with the user repository and staff assignment gateway.
    /// </summary>
    /// <param name="userRepository">Repository for user data persistence.</param>
    /// <param name="staffAssignmentGateway">Optional gateway for fetching active staff lot assignments.</param>
    public GetStaffUsersHandler(
        IUserRepository userRepository,
        IStaffAssignmentGrpcGateway? staffAssignmentGateway = null)
    {
        _userRepository = userRepository;
        _staffAssignmentGateway = staffAssignmentGateway ?? new EmptyStaffAssignmentGateway();
    }

    /// <summary>
    /// Handles the query to retrieve all active users belonging to the Staff role with pagination, filters, and current lot assignment.
    /// </summary>
    /// <param name="request">The get staff users query containing pagination parameters and filters.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A paged staff result DTO containing staff user records and pagination metadata.</returns>
    public async Task<PagedStaffResultDto> Handle(GetStaffUsersQuery request, CancellationToken cancellationToken)
    {
        var safePage = request.Page < 1 ? 1 : request.Page;
        var safePageSize = Math.Clamp(request.PageSize < 1 ? 6 : request.PageSize, 1, 50);

        var allUsers = await _userRepository.GetAllAsync(cancellationToken);

        // Filter role staff
        var staffUsers = allUsers
            .Where(u => u.RoleId == Roles.StaffId || string.Equals(u.Role?.RoleName, Roles.Staff, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Fetch active assignments for staff members
        var staffIds = staffUsers.Select(u => u.UserId).ToList();
        var assignmentMap = await _staffAssignmentGateway.GetActiveAssignmentsAsync(staffIds, cancellationToken);

        // Apply filters
        var filtered = staffUsers.Where(u =>
        {
            assignmentMap.TryGetValue(u.UserId, out var assignment);
            var isAssigned = assignment != null;

            // Filter isAssigned
            if (request.IsAssigned.HasValue)
            {
                if (request.IsAssigned.Value != isAssigned)
                {
                    return false;
                }
            }

            // Filter parkingLotId
            if (!string.IsNullOrWhiteSpace(request.ParkingLotId))
            {
                if (assignment == null || !string.Equals(assignment.ParkingLotId.ToString(), request.ParkingLotId, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            // Search filter (name, email, phone, lot name, lot code)
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                var matchName = u.FullName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false;
                var matchEmail = u.Email?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false;
                var matchPhone = u.PhoneNumber?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false;
                var matchLot = assignment?.LotName.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false;
                var matchCode = assignment?.LotCode.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false;

                if (!matchName && !matchEmail && !matchPhone && !matchLot && !matchCode)
                {
                    return false;
                }
            }

            return true;
        }).ToList();

        var totalCount = filtered.Count;
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)safePageSize);

        var pagedItems = filtered
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Email)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(u =>
            {
                assignmentMap.TryGetValue(u.UserId, out var a);
                CurrentAssignmentDto? currentAssignment = a != null
                    ? new CurrentAssignmentDto(
                        a.AssignmentId,
                        a.ParkingLotId,
                        a.LotName,
                        a.LotCode,
                        a.AssignedFrom)
                    : null;

                return new StaffUserResult(
                    u.UserId,
                    u.Email,
                    u.FullName,
                    u.PhoneNumber,
                    u.AvatarUrl,
                    u.Status,
                    u.Role?.RoleName ?? Roles.Staff,
                    u.CreatedAt,
                    currentAssignment
                );
            })
            .ToList();

        return new PagedStaffResultDto(pagedItems, safePage, safePageSize, totalCount, totalPages);
    }
}
