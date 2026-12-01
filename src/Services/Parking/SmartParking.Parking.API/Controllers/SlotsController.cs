using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;
using SmartParking.Parking.Application.Features.Slots.Queries.GetSlotsByFloor;
using SmartParking.Parking.API.Controllers.Base;

namespace SmartParking.Parking.API.Controllers;

[ApiController]
[Route("api/v1/slots")]
public class SlotsController : ApiControllerBase
{
    private readonly ISender _sender;

    public SlotsController(ISender sender) : base(sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Lấy thông tin tổng quan của bãi xe từ Database (Tên bãi, địa chỉ, kích thước, tổng số slot, số ô trống).
    /// Không truyền lotId: bãi mặc định (bãi seed 3D) như trước.
    /// </summary>
    [HttpGet("facility-info")]
    public async Task<IActionResult> GetFacilityInfo(CancellationToken cancellationToken = default, [FromQuery] string? lotId = null)
    {
        var result = await _sender.Send(new SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo.GetFacilityInfoQuery(lotId), cancellationToken);
        return Ok(ApiResponse<ParkingFacilityInfoDto>.Ok(result));
    }

    /// <summary>
    /// Retrieves facility summary information for multiple parking lots in a single batch query.
    /// </summary>
    /// <param name="lotIds">Optional comma-separated list of lot IDs or codes; omitted returns all active lots.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="ParkingFacilityInfoDto"/> summaries wrapped in <see cref="ApiResponse{T}"/>.</returns>
    [HttpGet("facility-info/batch")]
    public async Task<IActionResult> GetBatchFacilityInfo(
        [FromQuery] string? lotIds = null,
        CancellationToken cancellationToken = default)
    {
        var parsedIds = string.IsNullOrWhiteSpace(lotIds)
            ? Array.Empty<string>()
            : lotIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var result = await _sender.Send(
            new SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo.GetBatchFacilityInfoQuery(parsedIds),
            cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ParkingFacilityInfoDto>>.Ok(result));
    }

    /// <summary>
    /// Lấy danh sách toàn bộ các ô đỗ hoặc lọc theo số tầng (0: Tầng G, 1: Tầng 1, 2: Tầng 2, 3: Rooftop).
    /// Không truyền lotId: bãi mặc định (bãi seed 3D) như trước. A lotId (id or code) that matches no lot gives 404.
    /// Plate numbers are only included for staff on duty at the lot, its manager, or an admin (send the token).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetSlots([FromQuery] int? floor = null, CancellationToken cancellationToken = default, [FromQuery] string? lotId = null)
    {
        var result = await _sender.Send(new GetAllSlotsQuery(floor, lotId, GetLotCallerOrNull()), cancellationToken);
        return Ok(ApiResponse<IEnumerable<ParkingSlotDto>>.Ok(result));
    }

    /// <summary>
    /// Lấy danh sách toàn bộ các ô đỗ theo số tầng (0: Tầng G, 1: Tầng 1, 2: Tầng 2, 3: Rooftop)
    /// </summary>
    [HttpGet("floor-number/{floorNumber:int}")]
    public async Task<IActionResult> GetSlotsByFloorNumber(int floorNumber, CancellationToken cancellationToken = default, [FromQuery] string? lotId = null)
    {
        var result = await _sender.Send(new GetAllSlotsQuery(floorNumber, lotId, GetLotCallerOrNull()), cancellationToken);
        return Ok(ApiResponse<IEnumerable<ParkingSlotDto>>.Ok(result));
    }

    /// <summary>
    /// Lấy danh sách toàn bộ các ô đỗ theo tầng (Floor ID)
    /// </summary>
    [HttpGet("floor/{floorId:guid}")]
    public async Task<IActionResult> GetSlotsByFloor(Guid floorId, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetSlotsByFloorQuery(floorId), cancellationToken);
        return Ok(ApiResponse<IEnumerable<ParkingSlotDto>>.Ok(result));
    }

    /// <summary>
    /// Cập nhật trạng thái ô đỗ (Trống, Đặt trước, Đã đỗ, Bảo trì) và broadcast Real-time qua SignalR.
    /// Mã ô là duy nhất trong một bãi: mã có ở nhiều bãi thì phải truyền lotId (nếu không: 409).
    /// Only staff on duty at the slot's lot, the lot's manager or an admin may do it (403 otherwise); a slot held by a
    /// live paid booking cannot be set back to Available (400 SLOT_HAS_ACTIVE_RESERVATION).
    /// </summary>
    [HttpPatch("{slotCode}/status")]
    [Authorize(Roles = "Staff,Admin,Manager")]
    public async Task<IActionResult> UpdateSlotStatus(
        string slotCode,
        [FromBody] UpdateSlotStatusRequest request,
        CancellationToken cancellationToken,
        [FromQuery] Guid? lotId = null)
    {
        var command = new UpdateSlotStatusCommand(
            slotCode,
            request.Status,
            request.PlateNumber,
            request.Reason,
            lotId,
            GetLotCaller()
        );

        var updatedSlot = await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse<ParkingSlotDto>.Ok(updatedSlot, "Cập nhật trạng thái ô đỗ thành công."));
    }
}
