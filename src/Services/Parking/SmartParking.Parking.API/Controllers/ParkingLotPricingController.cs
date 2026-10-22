using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Models;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Pricing;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Tariff of a parking lot (US-2.1, đợt 3). Each change creates a new version; nothing is overwritten or deleted.
/// </summary>
[ApiController]
[Route("api/v1/parking-lots/{lotId:guid}/pricing")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public class ParkingLotPricingController : ApiControllerBase
{
    public ParkingLotPricingController(ISender sender) : base(sender)
    {
    }

    /// <summary>Bảng giá đang áp dụng (công khai).</summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<PricingPolicyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCurrent(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<PricingPolicyDto>.Ok(await Sender.Send(new GetEffectivePricingQuery(lotId, DateTime.UtcNow, IsAdmin()), cancellationToken)));

    /// <summary>Lịch sử các phiên bản bảng giá, mới nhất trước (Admin).</summary>
    [HttpGet("history")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<PricingPolicyDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<IReadOnlyList<PricingPolicyDto>>.Ok(await Sender.Send(new GetPricingHistoryQuery(lotId), cancellationToken)));

    /// <summary>Tạo phiên bản bảng giá mới (Admin). effectiveFrom bỏ trống = áp dụng ngay; cho phép tương lai, không cho quá khứ.</summary>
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
            request.HourlyMotorbikePrice,
            request.OvernightMotorbikeFee), cancellationToken);
        return Ok(ApiResponse<PricingPolicyDto>.Ok(result, PricingMessages.PricingUpdated));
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
