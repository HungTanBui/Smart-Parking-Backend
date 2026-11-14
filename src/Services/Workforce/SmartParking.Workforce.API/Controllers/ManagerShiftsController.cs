using SmartParking.Shared.Contracts.Responses;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Workforce.API.Authorization;
using SmartParking.Workforce.API.Controllers.Base;
using SmartParking.Workforce.API.DTOs;
using SmartParking.Workforce.Application.Features.Shifts;

namespace SmartParking.Workforce.API.Controllers;

/// <summary>
/// Manager endpoints for shift definitions and staff schedules at an owned parking lot.
/// </summary>
[ApiController]
[Route("api/v1/manager/parking-lots/{lotId:guid}")]
[Authorize(Policy = AuthorizationPolicies.ManagerOnly)]
[ServiceFilter(typeof(ManagedLotAccessFilter))]
public sealed class ManagerShiftsController : ApiControllerBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ManagerShiftsController"/> class.
    /// </summary>
    /// <param name="sender">The mediator sender.</param>
    public ManagerShiftsController(ISender sender) : base(sender)
    {
    }

    /// <summary>Lấy danh sách ca làm việc của bãi, có thể gồm cả ca đã ngừng hoạt động.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="includeInactive">Whether inactive shifts should be included.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lot's shift definitions.</returns>
    [HttpGet("shifts")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ShiftDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetShifts(
        Guid lotId,
        [FromQuery] bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetLotShiftsQuery(lotId, includeInactive), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ShiftDto>>.Ok(result));
    }

    /// <summary>Tạo một ca làm việc mới cho bãi.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="request">The shift definition.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created shift.</returns>
    [HttpPost("shifts")]
    [ProducesResponseType(typeof(ApiResponse<ShiftDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> CreateShift(
        Guid lotId,
        [FromBody] SaveShiftRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new CreateShiftCommand(
                lotId,
                request.Name,
                request.StartTime,
                request.EndTime,
                request.BreakMinutes,
                request.BreakStartTime),
            cancellationToken);
        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<ShiftDto>.Ok(result, ShiftMessages.ShiftCreated));
    }

    /// <summary>Cập nhật thông tin một ca làm việc mà không đổi các phân công đã tạo.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="shiftId">The shift identifier.</param>
    /// <param name="request">The replacement shift definition.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated shift.</returns>
    [HttpPut("shifts/{shiftId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ShiftDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> UpdateShift(
        Guid lotId,
        Guid shiftId,
        [FromBody] SaveShiftRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new UpdateShiftCommand(
                lotId,
                shiftId,
                request.Name,
                request.StartTime,
                request.EndTime,
                request.BreakMinutes,
                request.BreakStartTime),
            cancellationToken);
        return Ok(ApiResponse<ShiftDto>.Ok(result, ShiftMessages.ShiftUpdated));
    }

    /// <summary>Ngừng hoạt động một ca làm việc.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="shiftId">The shift identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A success response.</returns>
    [HttpDelete("shifts/{shiftId:guid}")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> DeactivateShift(
        Guid lotId,
        Guid shiftId,
        CancellationToken cancellationToken)
    {
        await Sender.Send(new DeactivateShiftCommand(lotId, shiftId), cancellationToken);
        return Ok(ApiResponse.SuccessResult(ShiftMessages.ShiftDeactivated));
    }

    /// <summary>Lấy lịch làm việc và nhân viên đang trực của bãi theo khoảng ngày.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="from">The optional first Vietnam work date.</param>
    /// <param name="to">The optional last Vietnam work date.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lot schedule.</returns>
    [HttpGet("schedule")]
    [ProducesResponseType(typeof(ApiResponse<ScheduleDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetSchedule(
        Guid lotId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetLotScheduleQuery(lotId, from, to), cancellationToken);
        return Ok(ApiResponse<ScheduleDto>.Ok(result));
    }

    /// <summary>Phân công một ca cho nhân viên vào một hoặc nhiều ngày.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="request">The multi-date assignment request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created assignments.</returns>
    [HttpPost("schedule")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<AssignmentDto>>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> AssignShifts(
        Guid lotId,
        [FromBody] AssignShiftsRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new AssignShiftsCommand(
                lotId,
                request.ShiftId,
                request.StaffUserId,
                request.Dates,
                request.PositionId,
                request.Note,
                GetUserId()),
            cancellationToken);
        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<IReadOnlyList<AssignmentDto>>.Ok(result, ShiftMessages.AssignmentCreated));
    }

    /// <summary>Xóa một phân công ca chưa bắt đầu chấm công.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="assignmentId">The shift-assignment identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A success response.</returns>
    [HttpDelete("schedule/{assignmentId:guid}")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> RemoveAssignment(
        Guid lotId,
        Guid assignmentId,
        CancellationToken cancellationToken)
    {
        await Sender.Send(new RemoveShiftAssignmentCommand(lotId, assignmentId), cancellationToken);
        return Ok(ApiResponse.SuccessResult(ShiftMessages.AssignmentRemoved));
    }
}
