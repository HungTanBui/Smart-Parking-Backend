using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Pricing;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Tariff of a parking lot (US-2.1, đợt 3). Each change creates a new version; nothing is overwritten or deleted.
/// The tariff in force is public (GET /api/v1/parking-lots/{lotId}/pricing); history and changes belong to the
/// lot's manager.
/// </summary>
[ApiController]
[Route("api/v1/manager/parking-lots/{lotId:guid}/pricing")]
[Authorize(Policy = AuthorizationPolicies.ManagerOnly)]
[ServiceFilter(typeof(ManagedLotAccessFilter))]
public class ParkingLotPricingController : ApiControllerBase
{
    public ParkingLotPricingController(ISender sender) : base(sender)
    {
    }

    /// <summary>Bảng giá đang áp dụng (công khai).</summary>
    [HttpGet]
    [HttpGet("/api/v1/parking-lots/{lotId:guid}/pricing")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<EffectivePricingDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCurrent(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<EffectivePricingDto>.Ok(await Sender.Send(new GetEffectivePricingQuery(lotId, DateTime.UtcNow, CanSeeLotInternals()), cancellationToken)));

    /// <summary>
    /// Dynamic pricing in force right now (public, US-6.2): the lot page warns customers before they drive in.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the multiplier applies now, its value and reason, the peak window, the occupancy rate and threshold.</returns>
    [HttpGet("/api/v1/parking-lots/{lotId:guid}/dynamic-pricing")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<DynamicPricingStatusDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDynamicPricing(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<DynamicPricingStatusDto>.Ok(await Sender.Send(new GetCurrentDynamicPricingQuery(lotId, DateTime.UtcNow, CanSeeLotInternals()), cancellationToken)));

    /// <summary>Lịch sử các phiên bản bảng giá, mới nhất trước (quản lý bãi).</summary>
    [HttpGet("history")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<PricingPolicyDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<IReadOnlyList<PricingPolicyDto>>.Ok(await Sender.Send(new GetPricingHistoryQuery(lotId), cancellationToken)));

    /// <summary>Tạo phiên bản bảng giá mới (quản lý bãi). effectiveFrom bỏ trống = áp dụng ngay; cho phép tương lai, không cho quá khứ.</summary>
    /// <param name="lotId">Lot whose tariff changes.</param>
    /// <param name="request">New values; fields left out keep the current ones, peakWindows replaces the weekly schedule.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created version (200), or 400 when invalid, overlapping or unchanged.</returns>
    [HttpPut]
    [ProducesResponseType(typeof(ApiResponse<PricingPolicyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid lotId, [FromBody] DTOs.UpdatePricingRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new UpdatePricingCommand(
            lotId,
            GetUserId(),
            request.EffectiveFrom,
            request.GraceMinutes,
            request.RoundingMinutes,
            request.FirstBlockMinutes,
            request.FirstBlockPrice,
            request.HourlyPrice,
            request.ExtendedBlockMinutes,
            request.ExtendedBlockPrice,
            request.OvernightFee,
            request.OvernightStart,
            request.OvernightEnd,
            request.MonthlyFee,
            request.MaxDynamicMultiplier,
            request.PeakStart,
            request.PeakEnd,
            request.OccupancyThresholdPercent,
            request.SecondPeakStart,
            request.SecondPeakEnd,
            request.PeakWeekdaysOnly,
            request.PeakMultiplier,
            request.OccupancyMultiplier,
            request.PeakWindows?.Select(w => new PeakWindowInput(w.Start, w.End, w.Days, w.Multiplier)).ToList()), cancellationToken);
        return Ok(ApiResponse<PricingPolicyDto>.Ok(result, PricingMessages.PricingUpdated));
    }
}
