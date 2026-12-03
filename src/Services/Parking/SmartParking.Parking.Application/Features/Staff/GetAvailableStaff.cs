using MediatR;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Staff;

/// <summary>Staff accounts a lot owner can assign: active Staff with no active assignment at any lot.</summary>
public record GetAvailableStaffQuery : IRequest<IReadOnlyList<AvailableStaffDto>>;

/// <summary>One assignable staff member. No email: the owner only needs to recognise and call the person.</summary>
public sealed record AvailableStaffDto(Guid StaffUserId, string FullName, string? PhoneNumber);

public class GetAvailableStaffHandler : IRequestHandler<GetAvailableStaffQuery, IReadOnlyList<AvailableStaffDto>>
{
    private readonly IStaffDirectory _directory;
    private readonly IStaffAssignmentRepository _assignments;

    public GetAvailableStaffHandler(IStaffDirectory directory, IStaffAssignmentRepository assignments)
    {
        _directory = directory;
        _assignments = assignments;
    }

    /// <summary>Lists active Staff from Identity minus everyone already on duty somewhere, sorted by name.</summary>
    public async Task<IReadOnlyList<AvailableStaffDto>> Handle(GetAvailableStaffQuery request, CancellationToken cancellationToken)
    {
        var staff = await _directory.ListActiveStaffAsync(cancellationToken);
        var active = await _assignments.GetAllAssignmentsAsync(activeOnly: true, ct: cancellationToken);
        var onDuty = active.Select(a => a.StaffUserId).ToHashSet();

        return staff
            .Where(s => !onDuty.Contains(s.UserId))
            .OrderBy(s => s.FullName, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new AvailableStaffDto(s.UserId, s.FullName, s.PhoneNumber))
            .ToList();
    }
}
