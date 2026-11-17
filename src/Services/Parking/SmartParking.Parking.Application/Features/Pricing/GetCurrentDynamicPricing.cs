using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.Pricing;

/// <summary>
/// Whether a car entering <paramref name="LotId"/> at <paramref name="AtUtc"/> would get a dynamic price, using the
/// same rule as check-in. Throws 404 when the lot does not exist or is hidden from the caller.
/// </summary>
/// <param name="LotId">Lot to check.</param>
/// <param name="AtUtc">Entry time to evaluate, in UTC.</param>
/// <param name="CallerIsAdmin">Whether the caller may see hidden lots.</param>
public record GetCurrentDynamicPricingQuery(Guid LotId, DateTime AtUtc, bool CallerIsAdmin = false) : IRequest<DynamicPricingStatusDto>;

public class GetCurrentDynamicPricingHandler : IRequestHandler<GetCurrentDynamicPricingQuery, DynamicPricingStatusDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly ILotPricingRepository _pricing;
    private readonly IParkingSlotRepository _slots;

    public GetCurrentDynamicPricingHandler(IParkingLotRepository lots, ILotPricingRepository pricing, IParkingSlotRepository slots)
    {
        _lots = lots;
        _pricing = pricing;
        _slots = slots;
    }

    /// <summary>
    /// Evaluates the lot's tariff in force and its current slot counts with <see cref="DynamicPricingPolicy"/>.
    /// </summary>
    /// <param name="request">Lot, time and caller visibility.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The multiplier, its reason, the peak windows, the occupancy rate, the lot's threshold and its multipliers.</returns>
    public async Task<DynamicPricingStatusDto> Handle(GetCurrentDynamicPricingQuery request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);

        var atUtc = DateTime.SpecifyKind(request.AtUtc, DateTimeKind.Utc);
        var terms = (await _pricing.GetEffectiveAsync(request.LotId, atUtc, cancellationToken))?.Terms ?? PricingTerms.Default;
        var counts = (await _slots.GetStatusCountsByLotsAsync([request.LotId], cancellationToken)).GetValueOrDefault(request.LotId)
            ?? LotSlotCounts.Empty;

        // Read-only view of the hysteresis state: the worker and check-in store it
        var nearlyFull = DynamicPricingPolicy.NextOccupancySurge(lot.OccupancySurgeActive, counts, terms.OccupancyThresholdPercent);
        var decision = DynamicPricingPolicy.Evaluate(terms, atUtc, nearlyFull);
        return new DynamicPricingStatusDto(
            Active: decision.Reason != DynamicPricingReason.None,
            Multiplier: decision.Multiplier,
            Reason: decision.Reason.ToString(),
            PeakStart: terms.PeakStart.ToString("HH:mm"),
            PeakEnd: terms.PeakEnd.ToString("HH:mm"),
            OccupancyRate: DynamicPricingPolicy.UsableOccupancyRate(counts),
            OccupancyThresholdPercent: terms.OccupancyThresholdPercent,
            SecondPeakStart: terms.SecondPeakStart?.ToString("HH:mm"),
            SecondPeakEnd: terms.SecondPeakEnd?.ToString("HH:mm"),
            PeakWeekdaysOnly: terms.PeakWeekdaysOnly,
            PeakMultiplier: terms.PeakMultiplier,
            OccupancyMultiplier: terms.OccupancyMultiplier,
            MaxDynamicMultiplier: terms.MaxDynamicMultiplier)
        {
            PeakWindows = PeakWindowDto.FromSchedule(terms.EffectivePeakWindows),
            TodayPeakWindows = PeakWindowDto.FromSchedule(DynamicPricingPolicy.WindowsForDayOf(terms, atUtc))
        };
    }
}
