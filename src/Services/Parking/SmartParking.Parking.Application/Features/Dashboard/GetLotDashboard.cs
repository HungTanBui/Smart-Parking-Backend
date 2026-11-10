using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Dashboard;

/// <summary>
/// Dashboard of a lot over [<paramref name="From"/>, <paramref name="To"/>] (Vietnam dates, both included).
/// Defaults: the last 7 days up to today. The caller must be the lot's manager (checked by the API).
/// </summary>
public record GetLotDashboardQuery(Guid LotId, DateOnly? From, DateOnly? To) : IRequest<LotDashboardDto>;

public class GetLotDashboardQueryValidator : AbstractValidator<GetLotDashboardQuery>
{
    public const int MaxDays = 92;

    public GetLotDashboardQueryValidator()
    {
        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.From.Value <= x.To.Value)
            .WithMessage(ParkingLotMessages.DashboardRangeInvalid)
            .OverridePropertyName("from");

        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.To.Value.DayNumber - x.From.Value.DayNumber < MaxDays)
            .WithMessage(ParkingLotMessages.DashboardRangeTooLong)
            .OverridePropertyName("to");
    }
}

public class GetLotDashboardHandler : IRequestHandler<GetLotDashboardQuery, LotDashboardDto>
{
    /// <summary>Vietnam has no daylight saving time: local = UTC + 7 h.</summary>
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    private const int DefaultDays = 7;

    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingSlotRepository _slots;
    private readonly ILotPricingRepository _pricing;

    public GetLotDashboardHandler(
        IParkingLotRepository lots,
        IParkingFloorRepository floors,
        IParkingSlotRepository slots,
        ILotPricingRepository pricing)
    {
        _lots = lots;
        _floors = floors;
        _slots = slots;
        _pricing = pricing;
    }

    public async Task<LotDashboardDto> Handle(GetLotDashboardQuery request, CancellationToken cancellationToken)
    {
        var lot = await _lots.GetSummaryAsync(request.LotId, cancellationToken) ?? throw ParkingLotErrors.NotFound();

        var nowUtc = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(nowUtc + VietnamOffset);
        var to = request.To ?? (request.From.HasValue ? request.From.Value.AddDays(DefaultDays - 1) : today);
        var from = request.From ?? to.AddDays(-(DefaultDays - 1));

        // [from 00:00, to + 1 day 00:00) Vietnam time, in UTC
        var fromUtc = DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue) - VietnamOffset, DateTimeKind.Utc);
        var toUtc = DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue) - VietnamOffset, DateTimeKind.Utc);

        var slots = (await _slots.GetSlotsOfLotAsync(lot.Id, null, cancellationToken)).ToList();
        var floors = await _floors.GetByLotAsync(lot.Id, cancellationToken);
        var counts = await _slots.GetStatusCountsByLotsAsync([lot.Id], cancellationToken);
        var history = await _slots.GetStatusHistoryOfLotAsync(lot.Id, fromUtc, toUtc, cancellationToken);
        var policy = await _pricing.GetEffectiveAsync(lot.Id, nowUtc, cancellationToken);

        var traffic = TrafficStats.From(history, from, to);

        return new LotDashboardDto(
            lot.Id,
            lot.Name,
            lot.Status.ToString(),
            from.ToString("yyyy-MM-dd"),
            to.ToString("yyyy-MM-dd"),
            LotSlotStatsDto.From(counts.GetValueOrDefault(lot.Id) ?? LotSlotCounts.Empty),
            traffic.CheckIns,
            traffic.CheckOuts,
            traffic.PeakHour,
            traffic.PeakHourCheckIns,
            traffic.AverageParkingMinutes,
            traffic.Hourly,
            traffic.Daily,
            floors.Select(f => FloorOccupancy(f, slots)).ToList(),
            SlotTypeUsage(slots),
            policy == null
                ? null
                : new DashboardPricingDto(
                    policy.Version,
                    policy.FirstBlockMinutes,
                    policy.FirstBlockPrice,
                    policy.HourlyPrice,
                    policy.OvernightFee,
                    policy.MonthlyFee,
                    policy.MaxDynamicMultiplier),
            Revenue: null,
            RevenueNote: ParkingLotMessages.RevenuePending);
    }

    private static FloorOccupancyDto FloorOccupancy(ParkingFloor floor, IReadOnlyList<ParkingSlot> slots)
    {
        var statuses = slots
            .Where(s => s.FloorId == floor.Id)
            .Select(s => ParkingSlot.EffectiveStatus(s.Status, floor.Status))
            .ToList();
        int Count(SlotStatus status) => statuses.Count(s => s == status);

        var occupied = Count(SlotStatus.Occupied);
        var reserved = Count(SlotStatus.Reserved);
        return new FloorOccupancyDto(
            floor.Id,
            floor.FloorNumber,
            floor.Name,
            floor.Status.ToString(),
            statuses.Count,
            Count(SlotStatus.Available),
            reserved,
            occupied,
            Count(SlotStatus.Maintenance),
            Count(SlotStatus.Unavailable),
            statuses.Count == 0 ? 0 : Math.Round((occupied + reserved) * 100.0 / statuses.Count, 1));
    }

    private static IReadOnlyList<SlotTypeUsageDto> SlotTypeUsage(IReadOnlyList<ParkingSlot> slots) =>
        Enum.GetValues<SlotType>()
            .Select(type =>
            {
                var ofType = slots.Where(s => s.SlotType == type).ToList();
                return new SlotTypeUsageDto(type.ToString(), ofType.Count, ofType.Count(s => s.IsInUse));
            })
            .ToList();

    /// <summary>Check-ins / check-outs per hour and day, peak hour and average parking time from the status history.</summary>
    private sealed record TrafficStats(
        int CheckIns,
        int CheckOuts,
        int? PeakHour,
        int PeakHourCheckIns,
        double? AverageParkingMinutes,
        IReadOnlyList<HourlyTrafficDto> Hourly,
        IReadOnlyList<DailyTrafficDto> Daily)
    {
        public static TrafficStats From(IReadOnlyList<SlotStatusHistory> history, DateOnly from, DateOnly to)
        {
            var hourlyIn = new int[24];
            var hourlyOut = new int[24];
            var dailyIn = new Dictionary<DateOnly, int>();
            var dailyOut = new Dictionary<DateOnly, int>();
            var lastCheckIn = new Dictionary<Guid, DateTime>();
            var durations = new List<double>();

            foreach (var change in history)
            {
                var local = DateTime.SpecifyKind(change.ChangedAt, DateTimeKind.Utc) + VietnamOffset;
                var day = DateOnly.FromDateTime(local);

                if (change.NewStatus == SlotStatus.Occupied && change.OldStatus != SlotStatus.Occupied)
                {
                    hourlyIn[local.Hour]++;
                    dailyIn[day] = dailyIn.GetValueOrDefault(day) + 1;
                    lastCheckIn[change.SlotId] = change.ChangedAt;
                }
                else if (change.OldStatus == SlotStatus.Occupied && change.NewStatus != SlotStatus.Occupied)
                {
                    hourlyOut[local.Hour]++;
                    dailyOut[day] = dailyOut.GetValueOrDefault(day) + 1;
                    if (lastCheckIn.Remove(change.SlotId, out var startedAt))
                    {
                        durations.Add((change.ChangedAt - startedAt).TotalMinutes);
                    }
                }
            }

            var checkIns = hourlyIn.Sum();
            var peakCount = hourlyIn.Max();
            int? peakHour = peakCount > 0 ? Array.IndexOf(hourlyIn, peakCount) : null;

            var daily = new List<DailyTrafficDto>();
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                daily.Add(new DailyTrafficDto(day.ToString("yyyy-MM-dd"), dailyIn.GetValueOrDefault(day), dailyOut.GetValueOrDefault(day)));
            }

            return new TrafficStats(
                checkIns,
                hourlyOut.Sum(),
                peakHour,
                peakCount,
                durations.Count == 0 ? null : Math.Round(durations.Average(), 1),
                Enumerable.Range(0, 24).Select(h => new HourlyTrafficDto(h, hourlyIn[h], hourlyOut[h])).ToList(),
                daily);
        }
    }
}
