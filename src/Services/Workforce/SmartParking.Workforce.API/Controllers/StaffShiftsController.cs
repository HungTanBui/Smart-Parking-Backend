using SmartParking.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Workforce.API.Controllers.Base;
using SmartParking.Workforce.API.DTOs;
using SmartParking.Workforce.Application.Features.StaffAttendance;
using SmartParking.Workforce.Application.Features.Shifts;

namespace SmartParking.Workforce.API.Controllers;

/// <summary>
/// Provides the authenticated staff member's shift and attendance operations.
/// </summary>
[ApiController]
[Route("api/v1/staff")]
[Authorize(Roles = "Staff")]
public sealed class StaffShiftsController : ApiControllerBase
{
    /// <summary>
    /// Returns the caller's assignments in an optional inclusive work-date range.
    /// </summary>
    /// <param name="from">The optional first Vietnam work date.</param>
    /// <param name="to">The optional last Vietnam work date.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The assignment response envelope.</returns>
    [HttpGet("shifts")]
    public async Task<IActionResult> GetMyShifts(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var data = await Sender.Send(new GetMyShiftsQuery(GetUserId(), from, to), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AssignmentDto>>.Ok(data));
    }

    /// <summary>
    /// Returns the caller's assignment whose window is open or attendance is working.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The current assignment response envelope, with null data when none exists.</returns>
    [HttpGet("shifts/current")]
    public async Task<IActionResult> GetMyCurrentShift(CancellationToken cancellationToken)
    {
        var data = await Sender.Send(new GetMyCurrentShiftQuery(GetUserId()), cancellationToken);
        return Ok(ApiResponse<AssignmentDto?>.Ok(data));
    }

    /// <summary>
    /// Clocks the caller into an owned assignment.
    /// </summary>
    /// <param name="assignmentId">The assignment identifier.</param>
    /// <param name="request">The location and face evidence.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated assignment response envelope.</returns>
    [HttpPost("shifts/{assignmentId:guid}/clock-in")]
    public async Task<IActionResult> ClockIn(
        Guid assignmentId,
        [FromBody] StaffClockRequest request,
        CancellationToken cancellationToken)
    {
        var data = await Sender.Send(
            new ClockInCommand(
                GetUserId(),
                assignmentId,
                request.Latitude,
                request.Longitude,
                request.FaceImages,
                request.Challenge),
            cancellationToken);
        return Ok(ApiResponse<AssignmentDto>.Ok(data, ShiftMessages.ClockedIn));
    }

    /// <summary>
    /// Clocks the caller out of an owned assignment.
    /// </summary>
    /// <param name="assignmentId">The assignment identifier.</param>
    /// <param name="request">The location and face evidence.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated assignment response envelope.</returns>
    [HttpPost("shifts/{assignmentId:guid}/clock-out")]
    public async Task<IActionResult> ClockOut(
        Guid assignmentId,
        [FromBody] StaffClockRequest request,
        CancellationToken cancellationToken)
    {
        var data = await Sender.Send(
            new ClockOutCommand(
                GetUserId(),
                assignmentId,
                request.Latitude,
                request.Longitude,
                request.FaceImages,
                request.Challenge),
            cancellationToken);
        return Ok(ApiResponse<AssignmentDto>.Ok(data, ShiftMessages.ClockedOut));
    }

    /// <summary>
    /// Returns a random liveness direction for the caller's next face capture.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The challenge response envelope.</returns>
    [HttpGet("face-challenge")]
    public async Task<IActionResult> GetFaceChallenge(CancellationToken cancellationToken)
    {
        var data = await Sender.Send(new GetFaceChallengeQuery(GetUserId()), cancellationToken);
        return Ok(ApiResponse<FaceChallengeDto>.Ok(data));
    }

    /// <summary>
    /// Submits an attendance correction for an owned past or current assignment.
    /// </summary>
    /// <param name="assignmentId">The assignment identifier.</param>
    /// <param name="request">The requested times and reason.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created correction response envelope.</returns>
    [HttpPost("shifts/{assignmentId:guid}/corrections")]
    public async Task<IActionResult> SubmitCorrection(
        Guid assignmentId,
        [FromBody] SubmitAttendanceCorrectionRequest request,
        CancellationToken cancellationToken)
    {
        var data = await Sender.Send(
            new SubmitCorrectionCommand(
                GetUserId(),
                assignmentId,
                request.RequestedClockIn,
                request.RequestedClockOut,
                request.Reason),
            cancellationToken);
        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<CorrectionDto>.Ok(data, ShiftMessages.CorrectionSubmitted));
    }

    /// <summary>
    /// Returns the caller's ended assignments and attendance totals.
    /// </summary>
    /// <param name="from">The optional first Vietnam work date.</param>
    /// <param name="to">The optional last Vietnam work date.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The attendance-history response envelope.</returns>
    [HttpGet("attendance")]
    public async Task<IActionResult> GetMyAttendance(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var data = await Sender.Send(new GetMyAttendanceQuery(GetUserId(), from, to), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AssignmentDto>>.Ok(data));
    }
}
