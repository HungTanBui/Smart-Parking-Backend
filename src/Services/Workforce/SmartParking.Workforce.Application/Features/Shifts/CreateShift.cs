using System.Globalization;
using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Creates a shift definition for a parking lot.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="Name">The shift name.</param>
/// <param name="StartTime">The Vietnam local start time formatted as HH:mm.</param>
/// <param name="EndTime">The Vietnam local end time formatted as HH:mm.</param>
/// <param name="BreakMinutes">The unpaid break duration.</param>
/// <param name="BreakStartTime">The Vietnam local break start (HH:mm); the middle of the shift when omitted.</param>
public sealed record CreateShiftCommand(
    Guid LotId,
    string Name,
    string StartTime,
    string EndTime,
    int BreakMinutes,
    string? BreakStartTime = null) : IRequest<ShiftDto>;

/// <summary>
/// Validates the request shape for shift creation.
/// </summary>
public sealed class CreateShiftCommandValidator : AbstractValidator<CreateShiftCommand>
{
    /// <summary>
    /// Initializes the shift-creation validation rules.
    /// </summary>
    public CreateShiftCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50);
        RuleFor(x => x.StartTime).NotEmpty();
        RuleFor(x => x.EndTime).NotEmpty();
    }
}

/// <summary>
/// Handles shift creation.
/// </summary>
public sealed class CreateShiftHandler : IRequestHandler<CreateShiftCommand, ShiftDto>
{
    private readonly IShiftRepository _shifts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreateShiftHandler"/> class.
    /// </summary>
    /// <param name="shifts">The shift repository.</param>
    /// <param name="unitOfWork">The parking unit of work.</param>
    /// <param name="timeProvider">The application clock.</param>
    public CreateShiftHandler(IShiftRepository shifts, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    {
        _shifts = shifts;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Validates the business rules and persists a new active shift.
    /// </summary>
    /// <param name="request">The shift-creation command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created shift.</returns>
    public async Task<ShiftDto> Handle(CreateShiftCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        if (await _shifts.ActiveNameExistsAsync(request.LotId, name, ct: cancellationToken))
        {
            throw new ConflictException(ShiftMessages.ShiftNameTaken, ShiftMessages.ShiftNameTakenCode);
        }

        var (startTime, endTime) = ShiftInput.ParseTimes(request.StartTime, request.EndTime);
        var breakStart = ShiftInput.ParseBreakStart(request.BreakMinutes, request.BreakStartTime);
        Shift shift;
        try
        {
            shift = Shift.Create(
                request.LotId,
                name,
                startTime,
                endTime,
                request.BreakMinutes,
                breakStart,
                _timeProvider.GetUtcNow());
        }
        catch (ArgumentException ex)
        {
            throw ShiftInput.ToBusinessError(ex);
        }

        await _shifts.AddAsync(shift, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ShiftDto.From(shift);
    }
}

/// <summary>
/// Parses shift request values shared by create and update use cases.
/// </summary>
internal static class ShiftInput
{
    /// <summary>
    /// Parses two exact HH:mm shift times or raises the stable shift-time business error.
    /// </summary>
    /// <param name="start">The submitted start time.</param>
    /// <param name="end">The submitted end time.</param>
    /// <returns>The parsed start and end times.</returns>
    public static (TimeOnly Start, TimeOnly End) ParseTimes(string start, string end)
    {
        if (!TimeOnly.TryParseExact(start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime) ||
            !TimeOnly.TryParseExact(end, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var endTime))
        {
            throw new BusinessRuleException(ShiftMessages.ShiftTimeInvalid, ShiftMessages.ShiftTimeInvalidCode);
        }

        return (startTime, endTime);
    }

    /// <summary>
    /// Parses the optional HH:mm break start; a shift without a break ignores it.
    /// </summary>
    /// <param name="breakMinutes">The break duration.</param>
    /// <param name="breakStart">The submitted break start.</param>
    /// <returns>The parsed break start, or null when there is no break.</returns>
    public static TimeOnly? ParseBreakStart(int breakMinutes, string? breakStart)
    {
        if (breakMinutes == 0 || string.IsNullOrWhiteSpace(breakStart))
        {
            return null; // no break, or the domain puts it in the middle of the shift
        }

        if (!TimeOnly.TryParseExact(breakStart, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            throw new BusinessRuleException(ShiftMessages.ShiftBreakInvalid, ShiftMessages.ShiftBreakInvalidCode);
        }

        return time;
    }

    /// <summary>
    /// Maps a domain validation failure to the matching stable business error.
    /// </summary>
    /// <param name="ex">The domain exception.</param>
    /// <returns>The business error to throw.</returns>
    public static BusinessRuleException ToBusinessError(ArgumentException ex) =>
        ex.ParamName is "breakStartTime"
            ? new BusinessRuleException(ShiftMessages.ShiftBreakInvalid, ShiftMessages.ShiftBreakInvalidCode)
            : new BusinessRuleException(ShiftMessages.ShiftTimeInvalid, ShiftMessages.ShiftTimeInvalidCode);
}
