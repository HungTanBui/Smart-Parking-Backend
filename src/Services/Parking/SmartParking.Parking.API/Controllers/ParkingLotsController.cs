using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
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
using SmartParking.Parking.Application.Features.ParkingLots.Commands.ChangeParkingLotStatus;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.CreateParkingLot;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.SetParkingLotActive;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.UpdateParkingLot;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLotById;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;
using SmartParking.Parking.Application.Features.Navigation.Queries.GetParkingLotEta;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Parking lot management (US-2.1, đợt 1). Anyone can read; only Admin can create, edit, change status
/// and deactivate. There is no DELETE: lots with history are only deactivated (OR-LOT-08).
/// </summary>
[ApiController]
[Route("api/v1/parking-lots")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public class ParkingLotsController : ApiControllerBase
{
    public ParkingLotsController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Danh sách bãi đang hoạt động (kể cả Closed/Maintenance), lọc theo tên/địa chỉ (không dấu), trạng thái,
    /// giá (min/max), khoảng cách (bán kính theo toạ độ người dùng), chỗ trống, trạm sạc EV, và sắp xếp (US-3.2).
    /// Admin gửi includeInactive=true để thấy cả bãi đã ngừng hoạt động.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ParkingLotDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetParkingLots(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] bool includeInactive = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] double? userLat = null,
        [FromQuery] double? userLng = null,
        [FromQuery] double? lat = null,
        [FromQuery] double? lng = null,
        [FromQuery] double? radiusMeters = null,
        [FromQuery] double? maxDistance = null,
        [FromQuery] long? minPrice = null,
        [FromQuery] long? maxPrice = null,
        [FromQuery] bool? hasAvailableSlots = null,
        [FromQuery] bool? onlyAvailable = null,
        [FromQuery] bool? hasEvCharging = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortOrder = null,
        CancellationToken cancellationToken = default)
    {
        var resolvedLat = userLat ?? lat;
        var resolvedLng = userLng ?? lng;
        var resolvedRadius = radiusMeters ?? maxDistance;
        var resolvedAvailable = hasAvailableSlots ?? onlyAvailable;

        var result = await Sender.Send(
            new GetParkingLotsQuery(
                search,
                status,
                includeInactive,
                page,
                pageSize,
                IsAdmin(),
                resolvedLat,
                resolvedLng,
                resolvedRadius,
                minPrice,
                maxPrice,
                resolvedAvailable,
                hasEvCharging,
                sortBy,
                sortOrder),
            cancellationToken);
        return Ok(ApiResponse<PagedResult<ParkingLotDto>>.Ok(result));
    }

    /// <summary>Chi tiết bãi + thống kê chỗ. Bãi đã ngừng hoạt động chỉ Admin xem được (người khác nhận 404).</summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetParkingLotById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetParkingLotByIdQuery(id, IsAdmin()), cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(result));
    }

    /// <summary>Tạo bãi đỗ (Admin). Không gửi code thì mã được tạo từ tên.</summary>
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
            request.SupportedVehicleTypes);

        var result = await Sender.Send(command, cancellationToken);
        return CreatedAtAction(
            nameof(GetParkingLotById),
            new { id = result.Id },
            ApiResponse<ParkingLotDto>.Ok(result, ParkingLotMessages.Created));
    }

    /// <summary>Sửa thông tin bãi (Admin, gửi đủ trường). Mã bãi không đổi được.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateParkingLot(Guid id, [FromBody] UpdateParkingLotRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateParkingLotCommand(
            id,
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
        return Ok(ApiResponse<ParkingLotDto>.Ok(result, ParkingLotMessages.Updated));
    }

    /// <summary>Đổi trạng thái Open / Closed / Maintenance (Admin), kèm lý do tùy chọn.</summary>
    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeStatus(Guid id, [FromBody] ChangeParkingLotStatusRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ChangeParkingLotStatusCommand(id, GetUserId(), request.Status, request.Reason),
            cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(result, ParkingLotMessages.StatusChanged));
    }

    /// <summary>Ngừng hoạt động bãi (Admin): ẩn khỏi danh sách công khai, giữ nguyên dữ liệu.</summary>
    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SetParkingLotActiveCommand(id, GetUserId(), Active: false), cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(result, ParkingLotMessages.Deactivated));
    }

    /// <summary>Cho bãi hoạt động lại (Admin).</summary>
    [HttpPost("{id:guid}/activate")]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SetParkingLotActiveCommand(id, GetUserId(), Active: true), cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(result, ParkingLotMessages.Activated));
    }

    /// <summary>
    /// Lấy ước tính khoảng cách và thời gian di chuyển (ETA) từ vị trí xuất phát đến bãi đỗ xe (US-3.3)
    /// </summary>
    /// <param name="id">Định danh của bãi đỗ xe</param>
    /// <param name="originLat">Vĩ độ điểm xuất phát</param>
    /// <param name="originLng">Kinh độ điểm xuất phát</param>
    /// <param name="mode">Phương thức di chuyển (mặc định: driving. Hỗ trợ: driving, motorcycle, walking, bicycling, transit)</param>
    /// <param name="cancellationToken">Cancellation token</param>
    [HttpGet("{id:guid}/eta")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<ParkingLotEtaResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetParkingLotEta(
        Guid id,
        [FromQuery] double originLat,
        [FromQuery] double originLng,
        [FromQuery] string? mode,
        CancellationToken cancellationToken)
    {
        var query = new GetParkingLotEtaQuery(id, originLat, originLng, mode);
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<ParkingLotEtaResponseDto>.Ok(result, "Ước tính thời gian di chuyển đến bãi đỗ xe thành công"));
    }

    private bool IsAdmin() =>
        User.Identity?.IsAuthenticated == true && User.IsInRole(AuthorizationPolicies.AdminRole);

    // Only called on [Authorize] actions, where the token always carries the user id
    private Guid GetUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(value, out var userId)
            ? userId
            : throw new UnauthorizedAccessException("The access token does not contain a valid user id.");
    }
}
