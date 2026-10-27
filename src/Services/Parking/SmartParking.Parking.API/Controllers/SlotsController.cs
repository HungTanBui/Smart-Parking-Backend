using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;
using SmartParking.Parking.Application.Features.Slots.Queries.GetSlotsByFloor;
using SmartParking.Parking.API.Models;

using SmartParking.Parking.API.Controllers.Base;

namespace SmartParking.Parking.API.Controllers;

[ApiController]
[Route("api/v1/slots")]
public class SlotsController : ApiControllerBase
{
    private readonly ISender _sender;
    private readonly IHubContext<ParkingHub, IParkingHubClient> _hubContext;

    public SlotsController(ISender sender, IHubContext<ParkingHub, IParkingHubClient> hubContext) : base(sender)
    {
        _sender = sender;
        _hubContext = hubContext;
    }

    /// <summary>
    /// Lấy thông tin tổng quan của bãi xe từ Database (Tên bãi, địa chỉ, kích thước, tổng số slot, số ô trống).
    /// Không truyền lotId: bãi mặc định (bãi seed 3D) như trước.
    /// </summary>
    [HttpGet("facility-info")]
    public async Task<IActionResult> GetFacilityInfo(CancellationToken cancellationToken, [FromQuery] string? lotId = null)
    {
        var result = await _sender.Send(new SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo.GetFacilityInfoQuery(lotId), cancellationToken);
        return Ok(ApiResponse<ParkingFacilityInfoDto>.Ok(result));
    }

    [NonAction]
    public Task<IActionResult> GetFacilityInfo(CancellationToken cancellationToken) => GetFacilityInfo(cancellationToken, null);

    /// <summary>
    /// Lấy danh sách toàn bộ các ô đỗ hoặc lọc theo số tầng (0: Tầng G, 1: Tầng 1, 2: Tầng 2, 3: Rooftop).
    /// Không truyền lotId: bãi mặc định (bãi seed 3D) như trước.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetSlots([FromQuery] int? floor, CancellationToken cancellationToken, [FromQuery] string? lotId = null)
    {
        var result = await _sender.Send(new GetAllSlotsQuery(floor, lotId), cancellationToken);
        return Ok(ApiResponse<IEnumerable<ParkingSlotDto>>.Ok(result));
    }

    [NonAction]
    public Task<IActionResult> GetSlots(int? floor, CancellationToken cancellationToken) => GetSlots(floor, cancellationToken, null);

    /// <summary>
    /// Lấy danh sách toàn bộ các ô đỗ theo số tầng (0: Tầng G, 1: Tầng 1, 2: Tầng 2, 3: Rooftop)
    /// </summary>
    [HttpGet("floor-number/{floorNumber:int}")]
    public async Task<IActionResult> GetSlotsByFloorNumber(int floorNumber, CancellationToken cancellationToken, [FromQuery] string? lotId = null)
    {
        var result = await _sender.Send(new GetAllSlotsQuery(floorNumber, lotId), cancellationToken);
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
            request.ReservedByUserId,
            request.ReservedUntil,
            request.Reason,
            lotId
        );

        var updatedSlot = await _sender.Send(command, cancellationToken);

        // Broadcast real-time SignalR event tới các client đang kết nối
        await _hubContext.Clients.Group($"floor_{updatedSlot.FloorId}")
            .SlotStatusChanged(updatedSlot);

        await _hubContext.Clients.All
            .SlotStatusChanged(updatedSlot);

        return Ok(ApiResponse<ParkingSlotDto>.Ok(updatedSlot, "Cập nhật trạng thái ô đỗ thành công."));
    }
}
