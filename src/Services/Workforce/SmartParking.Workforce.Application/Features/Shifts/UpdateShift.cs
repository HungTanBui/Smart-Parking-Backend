using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Domain.Interfaces;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Updates a shift definition without changing existing assignment snapshots.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="ShiftId">The shift identifier.</param>
/// <param name="Name">The new shift name.</param>
/// <param name="StartTime">The new Vietnam local start time formatted as HH:mm.</param>
/// <param name="EndTime">The new Vietnam local end time formatted as HH:mm.</param>
/// <param name="BreakMinutes">The new unpaid break duration.</param>
/// <param name="BreakStartTime">The new Vietnam local break start (HH:mm); required when there is a break.</param>
public sealed record UpdateShiftCommand(
    Guid LotId,
    Guid ShiftId,
    string Name,
    string StartTime,
    string EndTime,
    int BreakMinutes,
    string? BreakStartTime = null) : IRequest<ShiftDto>;

/// <summary>
/// Validates the request shape for shift updates.
/// </summary>
public sealed class UpdateShiftCommandValidator : AbstractValidator<UpdateShiftCommand>
{
    /// <summary>
    /// Initializes the shift-update validation rules.
    /// </summary>
    public UpdateShiftCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.ShiftId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50);
        RuleFor(x => x.StartTime).NotEmpty();
        RuleFor(x => x.EndTime).NotEmpty();
    }
}

/// <summary>
/// Handles shift updates.
/// </summary>
public sealed class UpdateShiftHandler : IRequestHandler<UpdateShiftCommand, ShiftDto>
{
    private readonly IShiftRepository _shifts;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateShiftHandler"/> class.
    /// </summary>
    /// <param name="shifts">The shift repository.</param>
    /// <param name="unitOfWork">The parking unit of work.</param>
    public UpdateShiftHandler(IShiftRepository shifts, IUnitOfWork unitOfWork)
    {
        _shifts = shifts;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Applies validated shift changes and persists them.
    /// </summary>
    /// <param name="request">The shift-update command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated shift.</returns>
    public async Task<ShiftDto> Handle(UpdateShiftCommand request, CancellationToken cancellationToken)
    {
        var shift = await _shifts.GetByIdAsync(request.ShiftId, cancellationToken);
        if (shift == null || shift.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(ShiftMessages.ShiftNotFoundCode, "shiftId", ShiftMessages.ShiftNotFound);
        }

        var name = request.Name.Trim();
        if (await _shifts.ActiveNameExistsAsync(request.LotId, name, request.ShiftId, cancellationToken))
        {
            throw new ConflictException(ShiftMessages.ShiftNameTaken, ShiftMessages.ShiftNameTakenCode);
        }

        var (startTime, endTime) = ShiftInput.ParseTimes(request.StartTime, request.EndTime);
        var breakStart = ShiftInput.ParseBreakStart(request.BreakMinutes, request.BreakStartTime);
        try
        {
            shift.Update(name, startTime, endTime, request.BreakMinutes, breakStart);
        }
        catch (ArgumentException ex)
        {
            throw ShiftInput.ToBusinessError(ex);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ShiftDto.From(shift);
    }
}
