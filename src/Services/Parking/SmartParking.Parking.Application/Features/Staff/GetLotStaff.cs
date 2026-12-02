using MediatR;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Staff;

/// <summary>
/// Staff currently on duty at a lot, with their names from Identity. Read-only view for the lot's manager;
/// the caller must own the lot (checked by the API).
/// </summary>
public record GetLotStaffQuery(Guid LotId) : IRequest<LotStaffDto>;

/// <summary>
/// Staff on duty at one lot. <see cref="DirectoryAvailable"/> is false when names could not be loaded
/// (Identity unreachable); the members are still listed, with null names.
/// </summary>
public sealed record LotStaffDto(Guid LotId, IReadOnlyList<LotStaffMemberDto> Staff, bool DirectoryAvailable);

/// <summary>
/// One staff member on duty. <see cref="AssignedFrom"/> is UTC. <see cref="IsActive"/> is false for a locked
/// account (still assigned, so the manager sees it). Name and phone are null when Identity did not return them.
/// </summary>
public sealed record LotStaffMemberDto(
    Guid StaffUserId,
    string? FullName,
    string? PhoneNumber,
    bool IsActive,
    DateTime AssignedFrom,
    string? Note,
    DateTime? AccountCreatedAt = null,
    string? AvatarUrl = null);

public class GetLotStaffHandler : IRequestHandler<GetLotStaffQuery, LotStaffDto>
{
    private readonly IStaffAssignmentRepository _assignments;
    private readonly IStaffDirectory _directory;

    public GetLotStaffHandler(IStaffAssignmentRepository assignments, IStaffDirectory directory)
    {
        _assignments = assignments;
        _directory = directory;
    }

    /// <summary>
    /// Lists the active staff assignments of the lot, enriched with Identity profile info and sorted by name (unknown names last).
    /// </summary>
    /// <param name="request">The query containing the parking lot identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lot staff directory result.</returns>
    public async Task<LotStaffDto> Handle(GetLotStaffQuery request, CancellationToken cancellationToken)
    {
        var assignments = await _assignments.GetActiveAssignmentsByLotIdAsync(request.LotId, cancellationToken);
        if (assignments.Count == 0)
        {
            return new LotStaffDto(request.LotId, [], DirectoryAvailable: true);
        }

        var directory = await _directory.GetByIdsAsync(assignments.Select(a => a.StaffUserId).ToList(), cancellationToken);

        var staff = assignments
            .Select(a =>
            {
                directory.Found.TryGetValue(a.StaffUserId, out var info);
                return new LotStaffMemberDto(
                    a.StaffUserId,
                    info?.FullName,
                    info?.PhoneNumber,
                    info?.IsActive ?? true,
                    a.AssignedFrom.UtcDateTime,
                    a.Note,
                    info?.CreatedAt,
                    info?.AvatarUrl);
            })
            .OrderBy(s => s.FullName == null)
            .ThenBy(s => s.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.AssignedFrom)
            .ToList();

        return new LotStaffDto(request.LotId, staff, directory.Available);
    }
}
