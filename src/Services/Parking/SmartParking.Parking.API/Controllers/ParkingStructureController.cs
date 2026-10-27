using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.DTOs;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingStructure.Floors;
using SmartParking.Parking.Application.Features.ParkingStructure.Slots;
using SmartParking.Parking.Application.Features.ParkingStructure.Zones;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Floors, zones and slots of a parking lot (US-2.1, đợt 2). Anyone can read the structure of an active lot
/// (GET /api/v1/parking-lots/{lotId}/...); only the lot's manager can change it (/api/v1/manager/parking-lots/{lotId}/...). Deleting is a soft delete and is refused while active slots / occupied or reserved slots remain.
/// </summary>
[ApiController]
[Route("api/v1/manager/parking-lots/{lotId:guid}")]
[Authorize(Policy = AuthorizationPolicies.ManagerOnly)]
[ServiceFilter(typeof(ManagedLotAccessFilter))]
public class ParkingStructureController : ApiControllerBase
{
    private readonly IHubContext<ParkingHub, IParkingHubClient> _hubContext;

    public ParkingStructureController(ISender sender, IHubContext<ParkingHub, IParkingHubClient> hubContext) : base(sender)
    {
        _hubContext = hubContext;
    }

    // ── Floors ───────────────────────────────────────────────────────────

    /// <summary>Danh sách tầng (kèm số khu, số ô).</summary>
    [HttpGet("floors")]
    [HttpGet("/api/v1/parking-lots/{lotId:guid}/floors")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<FloorDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetFloors(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<IReadOnlyList<FloorDto>>.Ok(await Sender.Send(new GetFloorsQuery(lotId, CanSeeLotInternals()), cancellationToken)));

    [HttpGet("floors/{floorId:guid}")]
    [HttpGet("/api/v1/parking-lots/{lotId:guid}/floors/{floorId:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<FloorDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetFloor(Guid lotId, Guid floorId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<FloorDto>.Ok(await Sender.Send(new GetFloorByIdQuery(lotId, floorId, CanSeeLotInternals()), cancellationToken)));

    /// <summary>Thêm tầng (Admin). Số tầng là duy nhất trong bãi.</summary>
    [HttpPost("floors")]
    [ProducesResponseType(typeof(ApiResponse<FloorDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateFloor(Guid lotId, [FromBody] CreateFloorRequest request, CancellationToken cancellationToken)
    {
        var floor = await Sender.Send(new CreateFloorCommand(
            lotId, GetUserId(), request.FloorNumber, request.Name, request.ShortName, request.SlotPrefix, request.Elevation, request.IsRooftop),
            cancellationToken);
        return CreatedAtAction(nameof(GetFloor), new { lotId, floorId = floor.Id }, ApiResponse<FloorDto>.Ok(floor, ParkingStructureMessages.FloorCreated));
    }

    [HttpPut("floors/{floorId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<FloorDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateFloor(Guid lotId, Guid floorId, [FromBody] UpdateFloorRequest request, CancellationToken cancellationToken)
    {
        var floor = await Sender.Send(new UpdateFloorCommand(
            lotId, floorId, GetUserId(), request.FloorNumber, request.Name, request.ShortName, request.Elevation, request.IsRooftop),
            cancellationToken);
        return Ok(ApiResponse<FloorDto>.Ok(floor, ParkingStructureMessages.FloorUpdated));
    }

    /// <summary>
    /// Mở tầng / chuyển cả tầng sang bảo trì (Admin). Ô trống của tầng bảo trì hiện là "Bảo trì" trên bản đồ và không
    /// nhận xe, đặt chỗ mới; xe đang đỗ / đã đặt vẫn ra vào bình thường (số lượng trả về để cảnh báo).
    /// </summary>
    [HttpPatch("floors/{floorId:guid}/status")]
    [ProducesResponseType(typeof(ApiResponse<FloorStatusChangeResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeFloorStatus(Guid lotId, Guid floorId, [FromBody] ChangeFloorStatusRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ChangeFloorStatusCommand(lotId, floorId, GetUserId(), request.Status, request.Reason), cancellationToken);

        // Maps update live: every free slot of the floor turned Maintenance (or back to Available)
        foreach (var slot in result.ChangedSlots)
        {
            await _hubContext.Clients.All.SlotStatusChanged(slot);
        }

        var available = result.IsUnderMaintenance ? 0 : result.ChangedSlots.Count;
        await _hubContext.Clients.Group($"floor_{floorId}").FloorCapacityChanged(floorId, available, result.Floor.SlotCount);

        var message = !result.IsUnderMaintenance
            ? ParkingStructureMessages.FloorReopened
            : result.OccupiedCount + result.ReservedCount > 0
                ? string.Format(ParkingStructureMessages.FloorUnderMaintenanceWithCars, result.OccupiedCount, result.ReservedCount)
                : ParkingStructureMessages.FloorUnderMaintenanceSet;

        return Ok(ApiResponse<FloorStatusChangeResponse>.Ok(
            new FloorStatusChangeResponse(result.Floor, result.OccupiedCount, result.ReservedCount), message));
    }

    /// <summary>Xóa tầng (xóa mềm, kèm các khu). Còn ô đang hoạt động → 409.</summary>
    [HttpDelete("floors/{floorId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteFloor(Guid lotId, Guid floorId, CancellationToken cancellationToken)
    {
        await Sender.Send(new DeleteFloorCommand(lotId, floorId, GetUserId()), cancellationToken);
        return Ok(ApiResponse<object>.Ok(null!, ParkingStructureMessages.FloorDeleted));
    }

    /// <summary>Lưu sơ đồ bố trí 2D/3D của tầng (Admin).</summary>
    [HttpPut("floors/{floorId:guid}/layout")]
    [HttpPost("floors/{floorId:guid}/layout")]
    [ProducesResponseType(typeof(ApiResponse<SaveFloorLayoutResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveFloorLayout(
        Guid lotId,
        Guid floorId,
        [FromBody] SaveFloorLayoutRequest request,
        CancellationToken cancellationToken)
    {
        var items = request.EffectiveSlots?
            .Select(x => new FloorSlotLayoutItemInput(
                x.Id,
                x.EffectiveSlotType,
                x.IsNearElevator,
                x.Row,
                x.Col,
                x.Orientation,
                x.Width,
                x.Height,
                x.PositionX,
                x.PositionY,
                x.PositionZ,
                x.RotationY))
            .ToList();

        var result = await Sender.Send(
            new SaveFloorLayoutCommand(lotId, floorId, GetUserId(), items),
            cancellationToken);

        await _hubContext.Clients.Group($"floor_{floorId}")
            .FloorLayoutUpdated(lotId, floorId);
        await _hubContext.Clients.Group($"lot_{lotId}")
            .FloorLayoutUpdated(lotId, floorId);
        await _hubContext.Clients.All
            .FloorLayoutUpdated(lotId, floorId);

        return Ok(ApiResponse<SaveFloorLayoutResultDto>.Ok(result, ParkingStructureMessages.FloorLayoutSaved));
    }

    // ── Zones ────────────────────────────────────────────────────────────

    /// <summary>Danh sách khu của một tầng.</summary>
    [HttpGet("floors/{floorId:guid}/zones")]
    [HttpGet("/api/v1/parking-lots/{lotId:guid}/floors/{floorId:guid}/zones")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ZoneDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetZones(Guid lotId, Guid floorId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<IReadOnlyList<ZoneDto>>.Ok(await Sender.Send(new GetZonesQuery(lotId, floorId, CanSeeLotInternals()), cancellationToken)));

    [HttpGet("zones/{zoneId:guid}")]
    [HttpGet("/api/v1/parking-lots/{lotId:guid}/zones/{zoneId:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<ZoneDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetZone(Guid lotId, Guid zoneId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<ZoneDto>.Ok(await Sender.Send(new GetZoneByIdQuery(lotId, zoneId, CanSeeLotInternals()), cancellationToken)));

    /// <summary>Thêm khu vào tầng (Admin). Mã khu là duy nhất trong bãi.</summary>
    [HttpPost("floors/{floorId:guid}/zones")]
    [ProducesResponseType(typeof(ApiResponse<ZoneDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateZone(Guid lotId, Guid floorId, [FromBody] CreateZoneRequest request, CancellationToken cancellationToken)
    {
        var zone = await Sender.Send(new CreateZoneCommand(lotId, floorId, GetUserId(), request.ZoneCode, request.ZoneName, request.Description), cancellationToken);
        return CreatedAtAction(nameof(GetZone), new { lotId, zoneId = zone.Id }, ApiResponse<ZoneDto>.Ok(zone, ParkingStructureMessages.ZoneCreated));
    }

    [HttpPut("zones/{zoneId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ZoneDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateZone(Guid lotId, Guid zoneId, [FromBody] UpdateZoneRequest request, CancellationToken cancellationToken)
    {
        var zone = await Sender.Send(new UpdateZoneCommand(lotId, zoneId, GetUserId(), request.ZoneName, request.Description), cancellationToken);
        return Ok(ApiResponse<ZoneDto>.Ok(zone, ParkingStructureMessages.ZoneUpdated));
    }

    /// <summary>Xóa khu (xóa mềm). Còn ô đang hoạt động → 409.</summary>
    [HttpDelete("zones/{zoneId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteZone(Guid lotId, Guid zoneId, CancellationToken cancellationToken)
    {
        await Sender.Send(new DeleteZoneCommand(lotId, zoneId, GetUserId()), cancellationToken);
        return Ok(ApiResponse<object>.Ok(null!, ParkingStructureMessages.ZoneDeleted));
    }

    // ── Slots ────────────────────────────────────────────────────────────

    /// <summary>Danh sách ô của một khu (enum dạng chuỗi).</summary>
    [HttpGet("zones/{zoneId:guid}/slots")]
    [HttpGet("/api/v1/parking-lots/{lotId:guid}/zones/{zoneId:guid}/slots")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ManagedSlotDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetZoneSlots(Guid lotId, Guid zoneId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<IReadOnlyList<ManagedSlotDto>>.Ok(await Sender.Send(new GetZoneSlotsQuery(lotId, zoneId, CanSeeLotInternals()), cancellationToken)));

    [HttpGet("slots/{slotId:guid}")]
    [HttpGet("/api/v1/parking-lots/{lotId:guid}/slots/{slotId:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<ManagedSlotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSlot(Guid lotId, Guid slotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<ManagedSlotDto>.Ok(await Sender.Send(new GetSlotByIdQuery(lotId, slotId, CanSeeLotInternals()), cancellationToken)));

    /// <summary>Tạo hàng loạt ô trong khu (Admin), mã tự sinh dạng "{tiền tố tầng}-{mã khu}{số}" như seed.</summary>
    [HttpPost("zones/{zoneId:guid}/slots/bulk")]
    [ProducesResponseType(typeof(ApiResponse<BulkCreateSlotsResult>), StatusCodes.Status201Created)]
    public async Task<IActionResult> BulkCreateSlots(Guid lotId, Guid zoneId, [FromBody] BulkCreateSlotsRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new BulkCreateSlotsCommand(lotId, zoneId, GetUserId(), request.Count, request.StartNumber, request.SlotType),
            cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<BulkCreateSlotsResult>.Ok(result, string.Format(ParkingStructureMessages.SlotsCreated, result.Slots.Count)));
    }

    /// <summary>Sửa ô (Admin): loại ô, gần thang máy, tọa độ 2D/3D (tùy chọn).</summary>
    [HttpPut("slots/{slotId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ManagedSlotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateSlot(Guid lotId, Guid slotId, [FromBody] UpdateSlotRequest request, CancellationToken cancellationToken)
    {
        var slot = await Sender.Send(new UpdateSlotCommand(
            lotId, slotId, GetUserId(), request.SlotType, request.IsNearElevator,
            request.PositionX, request.PositionY, request.PositionZ, request.RotationY,
            request.Row, request.Col, request.Orientation, request.Width, request.Height), cancellationToken);
        return Ok(ApiResponse<ManagedSlotDto>.Ok(slot, ParkingStructureMessages.SlotUpdated));
    }

    /// <summary>Cập nhật hàng loạt loại ô / trạng thái ô đỗ với Safety Switch (OR-LOT-04, OR-LOT-05).</summary>
    [HttpPatch("slots/batch")]
    [ProducesResponseType(typeof(ApiResponse<BatchUpdateSlotsResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> BatchUpdateSlots(
        Guid lotId,
        [FromBody] BatchUpdateSlotsRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new BatchUpdateSlotsCommand(
                lotId,
                GetUserId(),
                request.SlotIds,
                request.SlotType,
                request.Status,
                request.ApplySafetySwitch),
            cancellationToken);

        foreach (var floorGroup in result.RawSlots.GroupBy(s => s.FloorId))
        {
            var floorSlots = floorGroup.ToList();
            await _hubContext.Clients.Group($"floor_{floorGroup.Key}")
                .SlotsBatchUpdated(lotId, floorGroup.Key, floorSlots);
            await _hubContext.Clients.Group($"lot_{lotId}")
                .SlotsBatchUpdated(lotId, floorGroup.Key, floorSlots);
            await _hubContext.Clients.All
                .SlotsBatchUpdated(lotId, floorGroup.Key, floorSlots);
        }

        return Ok(ApiResponse<BatchUpdateSlotsResultDto>.Ok(
            result,
            string.Format(ParkingStructureMessages.SlotsBatchUpdated, result.UpdatedCount)));
    }

    /// <summary>Xóa ô (xóa mềm, giữ lịch sử). Ô đang đỗ hoặc đã đặt trước → 409.</summary>
    [HttpDelete("slots/{slotId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteSlot(Guid lotId, Guid slotId, CancellationToken cancellationToken)
    {
        await Sender.Send(new DeleteSlotCommand(lotId, slotId, GetUserId()), cancellationToken);
        return Ok(ApiResponse<object>.Ok(null!, ParkingStructureMessages.SlotDeleted));
    }
}
