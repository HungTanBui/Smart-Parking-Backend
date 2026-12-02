using System.Text.Json;
using MediatR;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;
using DetailedNotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;
using FaceEnrollmentEntity = SmartParking.Workforce.Domain.Entities.FaceEnrollment;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Query to retrieve the complete profile of a staff member assigned to a manager's parking lot,
/// including Identity details, face enrollment photo/status, and shift/attendance statistics.
/// </summary>
/// <param name="LotId">The managed parking lot identifier.</param>
/// <param name="StaffUserId">The assigned staff user identifier.</param>
public sealed record GetManagerStaffProfileQuery(Guid LotId, Guid StaffUserId) : IRequest<ManagerStaffProfileDto>;

/// <summary>
/// Complete profile summary of a staff member on duty at a parking lot for manager inspection.
/// </summary>
public sealed record ManagerStaffProfileDto(
    Guid StaffUserId,
    Guid LotId,
    string? FullName,
    string? PhoneNumber,
    bool IsActive,
    DateTime? AccountCreatedAt,
    string? AvatarUrl,
    DateTime AssignedFrom,
    bool DirectoryAvailable,
    StaffFaceProfileDto? FaceEnrollment,
    StaffShiftStatsDto ShiftStats,
    IReadOnlyList<StaffRecentShiftDto> RecentShifts);

/// <summary>
/// Face enrollment summary and decrypted review photo(s) for a staff member.
/// </summary>
public sealed record StaffFaceProfileDto(
    Guid Id,
    string Status,
    DateTime CreatedAt,
    DateTime? ReviewedAt,
    string? RejectReason,
    bool HasApprovedTemplate,
    IReadOnlyList<string> Photos);

/// <summary>
/// Aggregated shift and attendance counters for a staff member at the parking lot.
/// </summary>
public sealed record StaffShiftStatsDto(
    int TotalShifts,
    int CompletedShifts,
    int UpcomingShifts,
    bool WorkingNow,
    int TotalWorkedMinutes,
    int LateCount,
    int AbsentCount,
    int MissingClockOutCount);

/// <summary>
/// Summary row of a single scheduled or completed shift assignment for the staff member.
/// </summary>
public sealed record StaffRecentShiftDto(
    Guid AssignmentId,
    DateOnly WorkDate,
    string ShiftName,
    string Position,
    DateTime StartsAt,
    DateTime EndsAt,
    string Phase,
    DateTime? ClockInAt,
    DateTime? ClockOutAt,
    bool IsLate,
    int LateMinutes,
    int WorkedMinutes);

/// <summary>
/// Handles <see cref="GetManagerStaffProfileQuery"/> by aggregating Identity info, lot assignment,
/// face enrollment status/photo, and shift/attendance history for the requested staff member.
/// </summary>
public sealed class GetManagerStaffProfileHandler(
    IParkingLotGateway lots,
    IStaffDirectory directory,
    IFaceEnrollmentRepository enrollments,
    IFaceTemplateProtector protector,
    IShiftAssignmentRepository assignments,
    IAttendanceRepository attendances,
    TimeProvider time) : IRequestHandler<GetManagerStaffProfileQuery, ManagerStaffProfileDto>
{
    private const int RecentShiftsLimit = 6;

    /// <summary>
    /// Retrieves the full manager-visible profile for an assigned staff member at a lot.
    /// Throws a 404 not-found exception if the staff member is not currently assigned to that lot.
    /// </summary>
    /// <param name="request">The query identifying the lot and staff user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The aggregated staff profile DTO.</returns>
    public async Task<ManagerStaffProfileDto> Handle(GetManagerStaffProfileQuery request, CancellationToken cancellationToken)
    {
        var activeAssignments = await lots.GetActiveAssignmentsByLotIdAsync(request.LotId, cancellationToken);
        var lotAssignment = activeAssignments.FirstOrDefault(a => a.StaffUserId == request.StaffUserId);
        if (lotAssignment == null)
        {
            throw new DetailedNotFoundException(
                "STAFF_NOT_FOUND",
                "staffUserId",
                "Không tìm thấy nhân viên đang trực tại bãi này.");
        }

        var directoryResult = await directory.GetByIdsAsync([request.StaffUserId], cancellationToken);
        directoryResult.Found.TryGetValue(request.StaffUserId, out var person);

        var faceProfile = await BuildFaceProfileAsync(request.StaffUserId, cancellationToken);

        var staffShifts = await assignments.GetByLotAndStaffAsync(request.LotId, request.StaffUserId, cancellationToken);
        var attendanceRows = await attendances.GetByAssignmentIdsAsync(
            staffShifts.Select(s => s.Id).ToList(),
            cancellationToken);
        var attendanceByAssignment = attendanceRows.ToDictionary(a => a.ShiftAssignmentId);

        var now = time.GetUtcNow();
        var (stats, recentShifts) = BuildShiftSummary(staffShifts, attendanceByAssignment, now);

        return new ManagerStaffProfileDto(
            request.StaffUserId,
            request.LotId,
            person?.FullName,
            person?.PhoneNumber,
            person?.IsActive ?? true,
            person?.CreatedAt,
            person?.AvatarUrl,
            lotAssignment.AssignedFrom.UtcDateTime,
            directoryResult.Available,
            faceProfile,
            stats,
            recentShifts);
    }

    /// <summary>
    /// Loads the latest and approved face enrollments for the staff member and decrypts available review photos.
    /// </summary>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The face profile summary, or null if the staff member has never enrolled.</returns>
    private async Task<StaffFaceProfileDto?> BuildFaceProfileAsync(Guid staffUserId, CancellationToken cancellationToken)
    {
        var latest = await enrollments.GetLatestByStaffAsync(staffUserId, cancellationToken);
        if (latest == null)
        {
            return null;
        }

        var approved = await enrollments.GetLatestApprovedByStaffAsync(staffUserId, cancellationToken);
        var photos = DecryptPhotos(latest);
        if (photos.Count == 0 && approved != null && approved.Id != latest.Id)
        {
            photos = DecryptPhotos(approved);
        }

        return new StaffFaceProfileDto(
            latest.Id,
            latest.Status.ToString(),
            latest.CreatedAt.UtcDateTime,
            latest.ReviewedAt?.UtcDateTime,
            latest.RejectReason,
            approved != null,
            photos);
    }

    /// <summary>
    /// Decrypts the stored encrypted face enrollment photos array; returns empty if missing or invalid.
    /// </summary>
    /// <param name="enrollment">The face enrollment entity.</param>
    /// <returns>The list of base64/data-URI photo strings.</returns>
    private IReadOnlyList<string> DecryptPhotos(FaceEnrollmentEntity enrollment)
    {
        if (enrollment.EncryptedPhotos == null || protector.Unprotect(enrollment.EncryptedPhotos) is not { } json)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// Evaluates attendance phases and calculates aggregated shift counters alongside the newest shift entries.
    /// </summary>
    /// <param name="staffShifts">The staff member's shift assignments ordered newest first.</param>
    /// <param name="attendanceByAssignment">Map of shift assignment ID to attendance record.</param>
    /// <param name="now">The current UTC timestamp.</param>
    /// <returns>A tuple containing overall shift statistics and up to six recent/upcoming shifts.</returns>
    private static (StaffShiftStatsDto Stats, IReadOnlyList<StaffRecentShiftDto> RecentShifts) BuildShiftSummary(
        IReadOnlyList<ShiftAssignment> staffShifts,
        IReadOnlyDictionary<Guid, Attendance> attendanceByAssignment,
        DateTimeOffset now)
    {
        var completed = 0;
        var upcoming = 0;
        var workingNow = false;
        var totalWorkedMinutes = 0;
        var lateCount = 0;
        var absentCount = 0;
        var missingClockOutCount = 0;
        var recent = new List<StaffRecentShiftDto>(Math.Min(staffShifts.Count, RecentShiftsLimit));

        foreach (var assignment in staffShifts)
        {
            attendanceByAssignment.TryGetValue(assignment.Id, out var att);
            var state = ShiftClock.Evaluate(assignment, att, now);
            var workedMinutes = att is { ClockInAt: { } ci, ClockOutAt: { } co }
                ? ShiftClock.PaidWorkedMinutes(assignment, ci, co)
                : 0;

            if (state.Phase == AttendancePhase.Finished)
            {
                completed++;
                totalWorkedMinutes += workedMinutes;
            }
            else if (state.Phase is AttendancePhase.Upcoming or AttendancePhase.Open)
            {
                upcoming++;
            }
            else if (state.Phase == AttendancePhase.Working)
            {
                workingNow = true;
            }
            else if (state.Phase == AttendancePhase.Absent)
            {
                absentCount++;
            }
            else if (state.Phase == AttendancePhase.MissingClockOut)
            {
                missingClockOutCount++;
            }

            if (state.IsLate)
            {
                lateCount++;
            }

            if (recent.Count < RecentShiftsLimit)
            {
                recent.Add(new StaffRecentShiftDto(
                    assignment.Id,
                    assignment.WorkDate,
                    assignment.Shift?.Name ?? string.Empty,
                    assignment.PositionName,
                    assignment.StartsAt.UtcDateTime,
                    assignment.EndsAt.UtcDateTime,
                    state.Phase.ToString(),
                    att?.ClockInAt?.UtcDateTime,
                    att?.ClockOutAt?.UtcDateTime,
                    state.IsLate,
                    state.LateMinutes,
                    workedMinutes));
            }
        }

        var stats = new StaffShiftStatsDto(
            staffShifts.Count,
            completed,
            upcoming,
            workingNow,
            totalWorkedMinutes,
            lateCount,
            absentCount,
            missingClockOutCount);

        return (stats, recent);
    }
}
