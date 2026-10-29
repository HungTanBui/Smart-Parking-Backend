using MediatR;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Staff;

/// <summary>
/// The lot owner takes a staff member off duty at their lot. The assignment is ended, not deleted, so the
/// history stays; the person then shows up again among the staff that can be assigned.
/// </summary>
public record UnassignLotStaffCommand(Guid LotId, Guid StaffUserId) : IRequest;

public class UnassignLotStaffHandler : IRequestHandler<UnassignLotStaffCommand>
{
    private readonly IStaffAssignmentRepository _assignments;

    public UnassignLotStaffHandler(IStaffAssignmentRepository assignments)
    {
        _assignments = assignments;
    }

    /// <summary>Ends the active assignment at this lot (keeps its shift note); 404 when the person is not on duty here.</summary>
    public async Task Handle(UnassignLotStaffCommand request, CancellationToken cancellationToken)
    {
        var assignment = await LotStaffLookup.FindActiveAsync(_assignments, request.LotId, request.StaffUserId, cancellationToken);
        assignment.Deactivate();
        await _assignments.UpdateAsync(assignment, cancellationToken);
    }
}
