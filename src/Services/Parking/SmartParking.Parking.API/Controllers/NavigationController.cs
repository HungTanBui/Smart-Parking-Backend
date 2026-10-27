using MediatR;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Navigation.Queries.CalculateEta;

namespace SmartParking.Parking.API.Controllers;

[ApiController]
[Route("api/v1/navigation")]
public class NavigationController : ApiControllerBase
{
    private readonly ISender _sender;

    public NavigationController(ISender sender) : base(sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Tính toán ma trận khoảng cách và thời gian di chuyển (ETA) giữa hai toạ độ địa lý bất kỳ (US-3.3)
    /// </summary>
    /// <param name="request">Toạ độ điểm xuất phát và đích cùng phương thức di chuyển</param>
    /// <param name="cancellationToken">Cancellation token</param>
    [HttpPost("eta")]
    [ProducesResponseType(typeof(ApiResponse<TravelEstimateDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CalculateEta(
        [FromBody] CalculateEtaRequestDto request,
        CancellationToken cancellationToken)
    {
        var query = new CalculateEtaQuery(
            request.OriginLatitude,
            request.OriginLongitude,
            request.DestinationLatitude,
            request.DestinationLongitude,
            request.Mode);

        var result = await _sender.Send(query, cancellationToken);
        return Ok(ApiResponse<TravelEstimateDto>.Ok(result, "Tính toán khoảng cách và thời gian di chuyển thành công"));
    }
}
