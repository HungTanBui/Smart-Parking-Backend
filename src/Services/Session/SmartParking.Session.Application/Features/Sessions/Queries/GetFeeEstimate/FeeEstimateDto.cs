using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetFeeEstimate;

/// <summary>
/// Estimated fee (whole VND) for a planned stay, with its parts and the tariff used. <see cref="FeeVnd"/> includes the
/// peak surcharge explained by <see cref="PeakLines"/> (always set, possibly empty).
/// </summary>
public sealed record FeeEstimateDto(
    Guid LotId,
    int TotalMinutes,
    long FeeVnd,
    string FormattedDuration,
    FeeEstimateBreakdownDto Breakdown,
    FeeEstimatePricingDto Pricing,
    IReadOnlyList<PeakLineDto>? PeakLines = null)
{
    /// <summary>
    /// Builds the response from the calculator result.
    /// </summary>
    /// <param name="lotId">The parking lot ID.</param>
    /// <param name="detail">Result of <see cref="SessionFeeCalculator.CalculateDetailed"/>.</param>
    /// <param name="pricing">Tariff the fee was computed with.</param>
    /// <param name="hasTariff">False when the lot has no tariff version and the default tariff was used.</param>
    /// <param name="maxDynamicMultiplier">Highest dynamic multiplier the lot may apply at entry.</param>
    /// <returns>The estimate DTO.</returns>
    public static FeeEstimateDto From(
        Guid lotId, SessionFeeBreakdown detail, SessionPricingSnapshot pricing, bool hasTariff, decimal maxDynamicMultiplier) =>
        new(
            lotId,
            detail.TotalMinutes,
            detail.FeeVnd,
            detail.FormattedDuration,
            new FeeEstimateBreakdownDto(
                detail.GraceApplied,
                detail.BilledMinutes,
                detail.FirstBlockFeeVnd,
                detail.ExtraHours,
                detail.HourlyFeeVnd,
                detail.ExtendedBlocks,
                detail.ExtendedFeeVnd,
                detail.BaseFeeVnd,
                detail.OvernightPeriods,
                detail.OvernightFeeVnd,
                detail.PeakSurchargeVnd,
                detail.PeakMinutes,
                FeeBlockDto.FromAll(detail.Blocks)),
            new FeeEstimatePricingDto(
                hasTariff,
                pricing.GraceMinutes,
                pricing.RoundingMinutes,
                pricing.FirstBlockMinutes,
                pricing.FirstBlockPriceVnd,
                pricing.HourlyPriceVnd,
                pricing.ExtendedBlockMinutes,
                pricing.ExtendedBlockPriceVnd,
                pricing.OvernightFeeVnd,
                pricing.OvernightStart,
                pricing.OvernightEnd,
                maxDynamicMultiplier),
            PeakLineDto.FromAll(detail.PeakLines));
}

/// <summary>
/// Parts of the estimate: first block + extra hours + extended blocks = <see cref="BaseFeeVnd"/>; plus
/// <see cref="PeakSurchargeVnd"/> and the overnight fee = total. <see cref="Blocks"/> lists the base-fee blocks.
/// </summary>
public sealed record FeeEstimateBreakdownDto(
    bool GraceApplied,
    int BilledMinutes,
    long FirstBlockFeeVnd,
    long ExtraHours,
    long HourlyFeeVnd,
    long ExtendedBlocks,
    long ExtendedFeeVnd,
    long BaseFeeVnd,
    int OvernightPeriods,
    long OvernightFeeVnd,
    long PeakSurchargeVnd = 0,
    int PeakMinutes = 0,
    IReadOnlyList<FeeBlockDto>? Blocks = null);

/// <summary>
/// Tariff the estimate used. <see cref="MaxDynamicMultiplier"/> lets clients say the price may rise up to that factor
/// at peak hours or when the lot is nearly full.
/// </summary>
public sealed record FeeEstimatePricingDto(
    bool HasTariff,
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPriceVnd,
    long HourlyPriceVnd,
    int ExtendedBlockMinutes,
    long ExtendedBlockPriceVnd,
    long OvernightFeeVnd,
    string OvernightStart,
    string OvernightEnd,
    decimal MaxDynamicMultiplier);
