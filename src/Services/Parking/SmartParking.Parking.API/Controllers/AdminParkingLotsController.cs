using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.DTOs;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.AssignLotManager;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.CreateParkingLot;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.SetParkingLotActive;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Admin side of the parking lots: create a lot, assign it to its manager (lot owner), deactivate / reactivate.
/// Everything else about a lot (information, status, floors / zones / slots, pricing, dashboard) is done by its
/// manager under /api/v1/manager/parking-lots. There is no DELETE (OR-LOT-08).
/// </summary>
[ApiController]
[Route("api/v1/admin/parking-lots")]
[Route("api/admin/parking-lots")]
[Route("admin/parking-lots")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public class AdminParkingLotsController : ApiControllerBase
{
    public AdminParkingLotsController(ISender sender) : base(sender)
    {
    }

    /// <summary>Tất cả bãi (kể cả đã ngừng hoạt động khi includeInactive=true), kèm managerId.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ParkingLotDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetParkingLots(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] bool includeInactive = true,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 6,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new GetParkingLotsQuery(search, status, includeInactive, page, pageSize, CallerIsAdmin: true),
            cancellationToken);
        return Ok(ApiResponse<PagedResult<ParkingLotDto>>.Ok(result));
    }

    /// <summary>Tạo bãi đỗ. Không gửi code thì mã được tạo từ tên; managerId (tùy chọn) giao luôn bãi cho quản lý.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateParkingLot([FromBody] CreateParkingLotRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateParkingLotCommand(
            GetUserId(),
            request.Code,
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
            request.SupportedVehicleTypes,
            request.ManagerId);

        var result = await Sender.Send(command, cancellationToken);
        return Created(
            $"/api/v1/parking-lots/{result.Id}",
            ApiResponse<ParkingLotDto>.Ok(result, ParkingLotMessages.Created));
    }

    /// <summary>Giao bãi cho quản lý / đổi quản lý / bỏ quản lý (managerId = null).</summary>
    [HttpPut("{lotId:guid}/manager")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AssignManager(Guid lotId, [FromBody] AssignLotManagerRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new AssignLotManagerCommand(lotId, GetUserId(), request.ManagerId), cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(
            result,
            request.ManagerId.HasValue ? ParkingLotMessages.ManagerAssigned : ParkingLotMessages.ManagerRemoved));
    }

    /// <summary>Ngừng hoạt động bãi: ẩn khỏi danh sách công khai, giữ nguyên dữ liệu.</summary>
    [HttpPost("{lotId:guid}/deactivate")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(Guid lotId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SetParkingLotActiveCommand(lotId, GetUserId(), Active: false), cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(result, ParkingLotMessages.Deactivated));
    }

    /// <summary>Cho bãi hoạt động lại.</summary>
    [HttpPost("{lotId:guid}/activate")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Activate(Guid lotId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SetParkingLotActiveCommand(lotId, GetUserId(), Active: true), cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(result, ParkingLotMessages.Activated));
    }
}
