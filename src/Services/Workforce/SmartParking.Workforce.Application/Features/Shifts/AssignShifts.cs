using SmartParking.Workforce.Application.Interfaces;
using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Assigns one active shift to a staff member on one or more Vietnam work dates.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="ShiftId">The shift identifier.</param>
/// <param name="StaffUserId">The staff user identifier.</param>
/// <param name="Dates">The requested work dates.</param>
/// <param name="PositionId">The lot position identifier.</param>
/// <param name="Note">The optional assignment note.</param>
/// <param name="ManagerId">The assigning manager identifier.</param>
public sealed record AssignShiftsCommand(
    Guid LotId,
    Guid ShiftId,
    Guid StaffUserId,
    IReadOnlyList<DateOnly> Dates,
    Guid PositionId,
    string? Note,
    Guid ManagerId) : IRequest<IReadOnlyList<AssignmentDto>>;

/// <summary>
/// Validates the request shape for multi-date shift assignment.
/// </summary>
public sealed class AssignShiftsCommandValidator : AbstractValidator<AssignShiftsCommand>
{
    /// <summary>
    /// Initializes the shift-assignment validation rules.
    /// </summary>
    public AssignShiftsCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.ShiftId).NotEmpty();
        RuleFor(x => x.StaffUserId).NotEmpty();
        RuleFor(x => x.ManagerId).NotEmpty();
        RuleFor(x => x.Dates).NotNull().Must(x => x is { Count: >= 1 and <= 31 })
            .WithMessage("Danh sách ngày phải có từ 1 đến 31 ngày.");
        RuleFor(x => x.Dates).Must(x => x == null || x.Distinct().Count() == x.Count)
            .WithMessage("Danh sách ngày không được trùng lặp.");
        RuleFor(x => x.PositionId).NotEmpty().WithMessage("Vui lòng chọn vị trí làm việc.");
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

/// <summary>
/// Handles atomic multi-date shift assignment.
/// </summary>
public sealed class AssignShiftsHandler : IRequestHandler<AssignShiftsCommand, IReadOnlyList<AssignmentDto>>
{
    private readonly IShiftRepository _shifts;
    private readonly ILotPositionRepository _positions;
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IParkingLotGateway _staffAssignments;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssignShiftsHandler"/> class.
    /// </summary>
    /// <param name="shifts">The shift repository.</param>
    /// <param name="positions">The lot-position repository.</param>
    /// <param name="assignments">The shift-assignment repository.</param>
    /// <param name="staffAssignments">The lot staff-assignment repository.</param>
    /// <param name="unitOfWork">The parking unit of work.</param>
    /// <param name="timeProvider">The application clock.</param>
    public AssignShiftsHandler(
        IShiftRepository shifts,
        ILotPositionRepository positions,
        IShiftAssignmentRepository assignments,
        IParkingLotGateway staffAssignments,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _shifts = shifts;
        _positions = positions;
        _assignments = assignments;
        _staffAssignments = staffAssignments;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Checks every requested date, then the rest between shifts and the weekly hours of the whole batch, before
    /// adding the batch and saving exactly once.
    /// </summary>
    /// <param name="request">The multi-date assignment command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created assignment DTOs.</returns>
    /// <exception cref="BusinessRuleException">A date is in the past, or the batch leaves under 12 hours of rest or over 48 hours a week.</exception>
    /// <exception cref="ConflictException">A date overlaps another shift of the person.</exception>
    public async Task<IReadOnlyList<AssignmentDto>> Handle(
        AssignShiftsCommand request,
        CancellationToken cancellationToken)
    {
        var shift = await _shifts.GetByIdAsync(request.ShiftId, cancellationToken);
        if (shift == null || shift.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.ShiftNotFoundCode, "shiftId", ShiftMessages.ShiftNotFound);
        }

        if (!shift.IsActive)
        {
            throw new BusinessRuleException(ShiftMessages.ShiftInactive, ShiftMessages.ShiftInactiveCode);
        }

        var position = await _positions.GetByIdAsync(request.PositionId, cancellationToken);
        if (position == null || position.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.PositionNotFoundCode, "positionId", ShiftMessages.PositionNotFound);
        }

        if (!position.IsActive)
        {
            throw new BusinessRuleException(ShiftMessages.PositionInactive, ShiftMessages.PositionInactiveCode);
        }

        var lotStaff = await _staffAssignments.GetActiveAssignmentsByLotIdAsync(request.LotId, cancellationToken);
        if (!lotStaff.Any(x => x.StaffUserId == request.StaffUserId))
        {
            throw new BusinessRuleException(ShiftMessages.StaffNotOnLot, ShiftMessages.StaffNotOnLotCode);
        }

        var now = _timeProvider.GetUtcNow();
        var today = ShiftFormat.VietnamToday(now);
        var pending = new List<ShiftAssignment>(request.Dates.Count);

        foreach (var date in request.Dates.OrderBy(x => x))
        {
            var assignment = ShiftAssignment.Create(
                shift,
                request.StaffUserId,
                date,
                position,
                request.Note,
                request.ManagerId,
                now);

            if (date < today || (date == today && now >= assignment.EndsAt))
            {
                throw new BusinessRuleException(
                    $"{ShiftMessages.ShiftDateInPast} ({ShiftFormat.Date(date)})",
                    ShiftMessages.ShiftDateInPastCode);
            }

            var overlaps = await _assignments.GetByStaffAndTimeRangeAsync(
                request.StaffUserId, assignment.StartsAt, assignment.EndsAt, cancellationToken);
            if (overlaps.Count > 0 || pending.Any(x => ShiftClock.Overlaps(
                    x.StartsAt, x.EndsAt, assignment.StartsAt, assignment.EndsAt)))
            {
                throw new ConflictException(
                    $"{ShiftMessages.ShiftOverlap} ({ShiftFormat.Date(date)})",
                    ShiftMessages.ShiftOverlapCode);
            }

            pending.Add(assignment);
        }

        await ScheduleGuard.EnsureAllowedAsync(
            _assignments,
            [new ScheduleChange(request.StaffUserId, Who: null, pending, GivingAway: [])],
            cancellationToken);

        await _assignments.AddRangeAsync(pending, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return pending
            .Select(x => AssignmentDto.From(x, shift.Name, attendance: null, now))
            .ToList();
    }
}
