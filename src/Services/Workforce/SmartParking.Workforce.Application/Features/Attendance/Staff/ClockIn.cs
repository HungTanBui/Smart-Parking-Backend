using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Common.Security;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;
using DetailedNotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.StaffAttendance;

/// <summary>
/// Records clock-in evidence for one assignment owned by the authenticated staff member.
/// </summary>
public sealed record ClockInCommand(
    Guid StaffUserId,
    Guid AssignmentId,
    decimal? Latitude,
    decimal? Longitude,
    IReadOnlyList<string>? FaceImages,
    string? Challenge) : IRequest<AssignmentDto>;

/// <summary>
/// Validates clock-in identity and evidence fields.
/// </summary>
public sealed class ClockInCommandValidator : AbstractValidator<ClockInCommand>
{
    /// <summary>
    /// Initializes the clock-in validator.
    /// </summary>
    public ClockInCommandValidator()
    {
        RuleFor(x => x.StaffUserId).NotEmpty();
        RuleFor(x => x.AssignmentId).NotEmpty();
        RuleFor(x => x.Challenge).MaximumLength(50);
        StaffAttendanceSupport.AddClockEvidenceRules(
            this,
            x => x.Latitude,
            x => x.Longitude,
            x => x.FaceImages);
    }
}

/// <summary>
/// Enforces clock-in timing, lock, geofence, and face-verification rules.
/// </summary>
public sealed class ClockInHandler : IRequestHandler<ClockInCommand, AssignmentDto>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IAttendancePeriodLockRepository _locks;
    private readonly IParkingLotGateway _lots;
    private readonly IFaceVerifier _faceVerifier;
    private readonly AttendanceSettings _settings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ClockInHandler> _logger;
    private readonly LotAccess _lotAccess;

    /// <summary>
    /// Initializes the clock-in handler.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="locks">The attendance lock repository.</param>
    /// <param name="lots">The parking lot repository.</param>
    /// <param name="faceVerifier">The face verification service.</param>
    /// <param name="settings">The attendance switches (geofence on/off).</param>
    /// <param name="unitOfWork">The persistence unit of work.</param>
    /// <param name="timeProvider">The server time provider.</param>
    /// <param name="logger">The handler logger.</param>
    /// <param name="lotAccess">Checks that the staff member is still on duty at the lot.</param>
    public ClockInHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        IAttendancePeriodLockRepository locks,
        IParkingLotGateway lots,
        IFaceVerifier faceVerifier,
        AttendanceSettings settings,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        ILogger<ClockInHandler> logger,
        LotAccess lotAccess)
    {
        _assignments = assignments;
        _attendances = attendances;
        _locks = locks;
        _lots = lots;
        _faceVerifier = faceVerifier;
        _settings = settings;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _logger = logger;
        _lotAccess = lotAccess;
    }

    /// <summary>
    /// Records a clock-in when the assignment belongs to the caller and its window is open.
    /// </summary>
    /// <param name="request">The clock-in request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated assignment DTO.</returns>
    public async Task<AssignmentDto> Handle(ClockInCommand request, CancellationToken cancellationToken)
    {
        var assignment = await GetOwnedAssignmentAsync(request, cancellationToken);
        await StaffAttendanceSupport.EnsureOnDutyAsync(_lotAccess, assignment, cancellationToken);
        var now = _timeProvider.GetUtcNow();
        if (now < assignment.StartsAt.AddMinutes(-ShiftClock.ClockInEarlyMinutes) || now >= assignment.EndsAt)
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendanceOutsideWindow,
                ShiftMessages.AttendanceOutsideWindowCode);
        }

        var attendance = await _attendances.GetByAssignmentIdAsync(assignment.Id, cancellationToken);
        if (attendance?.ClockInAt != null)
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendanceAlreadyClockedIn,
                ShiftMessages.AttendanceAlreadyClockedInCode);
        }

        if (await _locks.IsLockedAsync(assignment.ParkingLotId, assignment.WorkDate, cancellationToken))
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendancePeriodLocked,
                ShiftMessages.AttendancePeriodLockedCode);
        }

        var lot = await _lots.GetSummaryAsync(assignment.ParkingLotId, cancellationToken)
            ?? throw new DetailedNotFoundException(
                ShiftMessages.ShiftAssignmentNotFoundCode,
                "assignmentId",
                ShiftMessages.ShiftAssignmentNotFound);
        var (distance, outsideGeofence) = StaffAttendanceSupport.CalculateGeofence(
            _settings.GeofenceEnabled,
            lot,
            request.Latitude,
            request.Longitude);
        var face = await StaffAttendanceSupport.VerifyFaceAsync(
            _faceVerifier,
            request.StaffUserId,
            request.FaceImages,
            request.Challenge,
            _logger,
            cancellationToken);

        var isNewAttendance = attendance == null;
        attendance ??= Attendance.Create(
            assignment.Id,
            assignment.ParkingLotId,
            request.StaffUserId,
            now);
        attendance.ClockIn(
            now,
            request.Latitude,
            request.Longitude,
            distance,
            outsideGeofence,
            face.Result,
            face.Score);
        if (isNewAttendance)
        {
            await _attendances.AddAsync(attendance, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return AssignmentDto.From(assignment, assignment.Shift.Name, attendance, now, lot.Name);
    }

    /// <summary>
    /// Loads an assignment and hides assignments owned by another staff member as not found.
    /// </summary>
    /// <param name="request">The clock-in request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The owned assignment.</returns>
    private async Task<ShiftAssignment> GetOwnedAssignmentAsync(
        ClockInCommand request,
        CancellationToken cancellationToken)
    {
        var assignment = await _assignments.GetByIdAsync(request.AssignmentId, cancellationToken);
        if (assignment == null || assignment.StaffUserId != request.StaffUserId)
        {
            throw new DetailedNotFoundException(
                ShiftMessages.ShiftAssignmentNotFoundCode,
                "assignmentId",
                ShiftMessages.ShiftAssignmentNotFound);
        }

        return assignment;
    }
}
