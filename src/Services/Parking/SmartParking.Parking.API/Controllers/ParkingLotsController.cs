using MediatR;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLotById;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.GetParkingLots;
using SmartParking.Parking.Application.Features.Navigation.Queries.GetParkingLotEta;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Public parking lot reads (list, detail, ETA). Writes moved to /api/v1/admin/parking-lots (create, assign a
/// manager, deactivate) and /api/v1/manager/parking-lots (the lot owner edits its lot).
/// </summary>
[ApiController]
[Route("api/v1/parking-lots")]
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
    [ProducesResponseType(typeof(ApiResponse<ParkingLotDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetParkingLotById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetParkingLotByIdQuery(id, IsAdmin()), cancellationToken);
        return Ok(ApiResponse<ParkingLotDto>.Ok(result));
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
}
