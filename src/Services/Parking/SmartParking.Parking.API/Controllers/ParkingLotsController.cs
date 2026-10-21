using MediatR;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Navigation.Queries.GetParkingLotEta;

namespace SmartParking.Parking.API.Controllers;

[ApiController]
[Route("api/v1/parking-lots")]
public class ParkingLotsController : ApiControllerBase
{
    private readonly ISender _sender;

    public ParkingLotsController(ISender sender) : base(sender)
    {
        _sender = sender;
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
        var result = await _sender.Send(query, cancellationToken);
        return Ok(ApiResponse<ParkingLotEtaResponseDto>.Ok(result, "Ước tính thời gian di chuyển đến bãi đỗ xe thành công"));
    }
}
