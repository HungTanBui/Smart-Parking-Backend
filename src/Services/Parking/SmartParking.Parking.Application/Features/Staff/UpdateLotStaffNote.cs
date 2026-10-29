using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Staff;

/// <summary>The lot owner changes the shift note of a staff member on duty at their lot (empty clears it).</summary>
public record UpdateLotStaffNoteCommand(Guid LotId, Guid StaffUserId, string? Note) : IRequest<LotStaffMemberDto>;

public class UpdateLotStaffNoteCommandValidator : AbstractValidator<UpdateLotStaffNoteCommand>
{
    public UpdateLotStaffNoteCommandValidator()
    {
        RuleFor(x => x.Note).MaximumLength(500).WithMessage(ManagerStaffMessages.NoteTooLong);
    }
}

public class UpdateLotStaffNoteHandler : IRequestHandler<UpdateLotStaffNoteCommand, LotStaffMemberDto>
{
    private readonly IStaffAssignmentRepository _assignments;
    private readonly IStaffDirectory _directory;

    public UpdateLotStaffNoteHandler(IStaffAssignmentRepository assignments, IStaffDirectory directory)
    {
        _assignments = assignments;
        _directory = directory;
    }

    /// <summary>Updates the note of the active assignment at this lot; 404 when the person is not on duty here.</summary>
    public async Task<LotStaffMemberDto> Handle(UpdateLotStaffNoteCommand request, CancellationToken cancellationToken)
    {
        var assignment = await LotStaffLookup.FindActiveAsync(_assignments, request.LotId, request.StaffUserId, cancellationToken);
        assignment.UpdateNote(request.Note);
        await _assignments.UpdateAsync(assignment, cancellationToken);

        var directory = await _directory.GetByIdsAsync([request.StaffUserId], cancellationToken);
        directory.Found.TryGetValue(request.StaffUserId, out var info);
        return new LotStaffMemberDto(
            request.StaffUserId, info?.FullName, info?.PhoneNumber, info?.IsActive ?? true, assignment.AssignedFrom.UtcDateTime, assignment.Note);
    }
}

/// <summary>Finds the active assignment of a staff member at one lot, shared by the note / unassign actions.</summary>
internal static class LotStaffLookup
{
    public static async Task<StaffAssignment> FindActiveAsync(
        IStaffAssignmentRepository assignments, Guid lotId, Guid staffUserId, CancellationToken cancellationToken)
    {
        var onLot = await assignments.GetActiveAssignmentsByLotIdAsync(lotId, cancellationToken);
        return onLot.FirstOrDefault(a => a.StaffUserId == staffUserId)
            ?? throw new NotFoundException(ManagerStaffMessages.NotOnLotCode, "staffUserId", ManagerStaffMessages.NotOnLot);
    }
}
