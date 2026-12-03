using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.DTOs;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Dashboard;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.ChangeParkingLotStatus;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.UpdateParkingLot;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLotById;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;
using SmartParking.Parking.Application.Features.Staff;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Lot owner (Manager) side: the lots assigned to the signed-in manager, their information, status and dashboard.
/// Floors / zones / slots and pricing of a lot are under the same prefix (ParkingStructureController,
/// ParkingLotPricingController). A lot of another manager answers 404 (<see cref="ManagedLotAccessFilter"/>).
/// </summary>
[ApiController]
[Route("api/v1/manager/parking-lots")]
[Authorize(Policy = AuthorizationPolicies.ManagerOnly)]
[ServiceFilter(typeof(ManagedLotAccessFilter))]
public class ManagerParkingLotsController : ApiControllerBase
{
    public ManagerParkingLotsController(ISender sender) : base(sender)
    {
    }

    // The caller is the manager: their own id adds nothing (the admin lot list keeps it for assigning managers)
    private static ParkingLotDto WithoutManager(ParkingLotDto lot) => lot with { ManagerId = null };

    /// <summary>Bãi của tôi (kể cả bãi Admin đã ngừng hoạt động).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ParkingLotDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyLots(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new GetParkingLotsQuery(search, status, IncludeInactive: true, page, pageSize, CallerIsAdmin: true, ManagerId: GetUserId()),
            cancellationToken);
        return Ok(ApiResponse<PagedResult<ParkingLotDto>>.Ok(result with { Items = result.Items.Select(WithoutManager).ToList() }));
    }

    /// <summary>Chi tiết bãi của tôi + thống kê chỗ.</summary>
    [HttpGet("{lotId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMyLot(Guid lotId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetParkingLotByIdQuery(lotId, CallerIsAdmin: true), cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(WithoutManager(result)));
    }

    /// <summary>Updates parking lot details for the owning manager.</summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="request">The update payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated parking lot.</returns>
    [HttpPut("{lotId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateParkingLot(Guid lotId, [FromBody] UpdateParkingLotRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateParkingLotCommand(
            lotId,
            GetUserId(),
            request.Name,
            request.Address,
            request.Description,
            request.Latitude,
            request.Longitude,
            request.EntranceLatitude,
            request.EntranceLongitude,
            request.Is24Hours,
            request.OpenTime,
            request.CloseTime,
            request.ContactPhone,
            request.HeightLimitMeters,
            request.IsCovered,
            request.Amenities,
            request.SearchRadiusMeters,
            request.SupportedVehicleTypes);

        var result = await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(WithoutManager(result), ErrorCodes.MSG_PARKING_LOT_UPDATED));
    }

    /// <summary>Changes the operational status of a parking lot (Open, Closed, or Maintenance).</summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="request">The status change request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated parking lot.</returns>
    [HttpPatch("{lotId:guid}/status")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeStatus(Guid lotId, [FromBody] ChangeParkingLotStatusRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ChangeParkingLotStatusCommand(lotId, GetUserId(), request.Status, request.Reason),
            cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(WithoutManager(result), ErrorCodes.MSG_PARKING_LOT_STATUS_CHANGED));
    }

    /// <summary>
    /// Dashboard của bãi trong khoảng ngày (giờ Việt Nam, mặc định 7 ngày gần nhất, tối đa 92 ngày):
    /// lấp đầy, lượt vào / ra theo giờ và theo ngày, giờ cao điểm, theo tầng, theo loại ô, bảng giá.
    /// </summary>
    [HttpGet("{lotId:guid}/dashboard")]
    [ProducesResponseType(typeof(ApiResponse<LotDashboardDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDashboard(Guid lotId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetLotDashboardQuery(lotId, from, to), cancellationToken);
        return Ok(ApiResponse<LotDashboardDto>.Ok(result));
    }

    /// <summary>
    /// Exports a styled multi-sheet Excel (<c>.xlsx</c>) revenue, traffic, and operations report
    /// for a parking lot covering <c>all</c> time, a single <c>year</c>, or a single <c>month</c>.
    /// </summary>
    /// <param name="lotId">Target parking lot identifier.</param>
    /// <param name="scope">Report scope: <c>all</c>, <c>year</c>, or <c>month</c>.</param>
    /// <param name="year">Target calendar year in Vietnam time (required when <paramref name="scope"/> is <c>year</c> or <c>month</c>).</param>
    /// <param name="month">Target calendar month 1–12 (required when <paramref name="scope"/> is <c>month</c>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Downloadable <c>.xlsx</c> report workbook.</returns>
    [HttpGet("{lotId:guid}/dashboard/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportDashboard(
        Guid lotId,
        [FromQuery] string scope = "all",
        [FromQuery] int? year = null,
        [FromQuery] int? month = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ExportLotDashboardReportQuery(lotId, scope, year, month), cancellationToken);
        return File(
            result.Content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            result.FileName);
    }

    /// <summary>
    /// Returns available Vietnam-time years and months (<c>yyyy-MM</c>) with recorded activity or revenue for report filtering.
    /// </summary>
    /// <param name="lotId">Target parking lot identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Available years and months ordered newest first.</returns>
    [HttpGet("{lotId:guid}/dashboard/export-options")]
    [ProducesResponseType(typeof(ApiResponse<LotDashboardExportOptionsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDashboardExportOptions(Guid lotId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetLotDashboardExportOptionsQuery(lotId), cancellationToken);
        return Ok(ApiResponse<LotDashboardExportOptionsDto>.Ok(result));
    }

    /// <summary>
    /// Staff currently on duty at the lot (read-only): name, phone, on duty since (UTC), note. Names come from
    /// Identity; when it cannot be reached the list is still returned with <c>directoryAvailable = false</c>.
    /// </summary>
    [HttpGet("{lotId:guid}/staff")]
    [ProducesResponseType(typeof(ApiResponse<LotStaffDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetStaff(Guid lotId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetLotStaffQuery(lotId), cancellationToken);
        return Ok(ApiResponse<LotStaffDto>.Ok(result));
    }

    /// <summary>
    /// Staff the signed-in manager can assign: active Staff accounts not on duty at any lot (name and phone, no email).
    /// 503 when Identity cannot be reached.
    /// </summary>
    [HttpGet("~/api/v1/manager/staff/available")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<AvailableStaffDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetAvailableStaff(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAvailableStaffQuery(), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AvailableStaffDto>>.Ok(result));
    }

    /// <summary>
    /// Puts a staff member on duty at this lot. 422 when the account is not an active Staff, 409 when the person
    /// is already on duty at any lot (one lot per staff member), 503 when Identity cannot be reached.
    /// </summary>
    [HttpPost("{lotId:guid}/staff")]
    [ProducesResponseType(typeof(ApiResponse<LotStaffMemberDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> AssignStaff(
        Guid lotId,
        [FromBody] AssignLotStaffRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new AssignLotStaffCommand(lotId, request.StaffUserId, request.Note, GetUserId()), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, ApiResponse<LotStaffMemberDto>.Ok(result.Member, ManagerStaffMessages.Assigned));
    }

    /// <summary>Changes the shift note of a staff member on duty at this lot. 404 when the person is not on duty here.</summary>
    [HttpPatch("{lotId:guid}/staff/{staffUserId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<LotStaffMemberDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStaffNote(
        Guid lotId, Guid staffUserId, [FromBody] UpdateLotStaffNoteRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new UpdateLotStaffNoteCommand(lotId, staffUserId, request.Note), cancellationToken);
        return Ok(ApiResponse<LotStaffMemberDto>.Ok(result, ManagerStaffMessages.NoteUpdated));
    }

    /// <summary>
    /// Takes a staff member off duty at this lot (the assignment is ended, history kept). 404 when the person is
    /// not on duty here.
    /// </summary>
    [HttpDelete("{lotId:guid}/staff/{staffUserId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UnassignStaff(
        Guid lotId,
        Guid staffUserId,
        CancellationToken cancellationToken)
    {
        await Sender.Send(new UnassignLotStaffCommand(lotId, staffUserId), cancellationToken);
        return NoContent();
    }
}
