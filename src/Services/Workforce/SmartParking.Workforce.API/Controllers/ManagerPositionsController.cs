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
/// Manager endpoints for the duty positions (Cổng vào, Khu sạc EV…) staff are assigned to at an owned parking lot.
/// </summary>
[ApiController]
[Route("api/v1/manager/parking-lots/{lotId:guid}/positions")]
[Authorize(Policy = AuthorizationPolicies.ManagerOnly)]
[ServiceFilter(typeof(ManagedLotAccessFilter))]
public sealed class ManagerPositionsController : ApiControllerBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ManagerPositionsController"/> class.
    /// </summary>
    /// <param name="sender">The mediator sender.</param>
    public ManagerPositionsController(ISender sender) : base(sender)
    {
    }

    /// <summary>Lấy danh sách vị trí làm việc của bãi, có thể gồm cả vị trí đã ngừng dùng.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="includeInactive">Whether deactivated positions should be included.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lot's positions in display order.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LotPositionDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetPositions(
        Guid lotId,
        [FromQuery] bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetLotPositionsQuery(lotId, includeInactive), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<LotPositionDto>>.Ok(result));
    }

    /// <summary>Thêm vị trí làm việc cho bãi.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="request">The position.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created position.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<LotPositionDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> CreatePosition(
        Guid lotId,
        [FromBody] SaveLotPositionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new CreateLotPositionCommand(lotId, request.Name, request.SortOrder),
            cancellationToken);
        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<LotPositionDto>.Ok(result, ShiftMessages.PositionCreated));
    }

    /// <summary>Đổi tên, thứ tự, ngừng dùng hoặc dùng lại một vị trí làm việc.</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="positionId">The position identifier.</param>
    /// <param name="request">The replacement values.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated position.</returns>
    [HttpPut("{positionId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<LotPositionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> UpdatePosition(
        Guid lotId,
        Guid positionId,
        [FromBody] SaveLotPositionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new UpdateLotPositionCommand(lotId, positionId, request.Name, request.SortOrder, request.IsActive),
            cancellationToken);
        return Ok(ApiResponse<LotPositionDto>.Ok(result, ShiftMessages.PositionUpdated));
    }

    /// <summary>Ngừng dùng một vị trí làm việc (không xoá, để giữ lịch sử phân công).</summary>
    /// <param name="lotId">The managed parking lot identifier.</param>
    /// <param name="positionId">The position identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A success response.</returns>
    [HttpDelete("{positionId:guid}")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> DeactivatePosition(
        Guid lotId,
        Guid positionId,
        CancellationToken cancellationToken)
    {
        await Sender.Send(new DeactivateLotPositionCommand(lotId, positionId), cancellationToken);
        return Ok(ApiResponse.SuccessResult(ShiftMessages.PositionDeactivated));
    }
}
