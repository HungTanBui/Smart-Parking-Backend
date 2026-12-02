using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Dashboard;

/// <summary>
/// Dashboard of a lot over [<paramref name="From"/>, <paramref name="To"/>] (Vietnam dates, both included).
/// Defaults: the last 7 days up to today. The caller must be the lot's manager (checked by the API).
/// </summary>
public record GetLotDashboardQuery(Guid LotId, DateOnly? From, DateOnly? To) : IRequest<LotDashboardDto>;

/// <summary>
/// Validates <see cref="GetLotDashboardQuery"/> date ordering and maximum 366-day span.
/// </summary>
public class GetLotDashboardQueryValidator : AbstractValidator<GetLotDashboardQuery>
{
    public const int MaxDays = 366;

    /// <summary>
    /// Initializes validation rules for <see cref="GetLotDashboardQuery"/>.
    /// </summary>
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

/// <summary>
/// Handles <see cref="GetLotDashboardQuery"/> by aggregating slot statuses, live Booking holds,
/// status-history traffic metrics, effective pricing, and Payment Service revenue for a parking lot.
/// </summary>
public class GetLotDashboardHandler : IRequestHandler<GetLotDashboardQuery, LotDashboardDto>
{
    /// <summary>Vietnam has no daylight saving time: local = UTC + 7 h.</summary>
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    private const int DefaultDays = 7;

    private readonly IParkingLotRepository _lots;
    private readonly IParkingFloorRepository _floors;
    private readonly IParkingSlotRepository _slots;
    private readonly ILotPricingRepository _pricing;
    private readonly ILotBookingSnapshotGateway? _bookingSnapshots;
    private readonly ILotRevenueGateway? _revenueGateway;

    /// <summary>
    /// Initializes a new instance of <see cref="GetLotDashboardHandler"/>.
    /// </summary>
    /// <param name="lots">Parking lot repository.</param>
    /// <param name="floors">Parking floor repository.</param>
    /// <param name="slots">Parking slot repository.</param>
    /// <param name="pricing">Lot pricing repository.</param>
    /// <param name="bookingSnapshots">Optional gateway fetching live booking snapshots for slot status reconciliation.</param>
    /// <param name="revenueGateway">Optional gateway fetching lot revenue metrics and recent payments from Payment Service.</param>
    public GetLotDashboardHandler(
        IParkingLotRepository lots,
        IParkingFloorRepository floors,
        IParkingSlotRepository slots,
        ILotPricingRepository pricing,
        ILotBookingSnapshotGateway? bookingSnapshots = null,
        ILotRevenueGateway? revenueGateway = null)
    {
        _lots = lots;
        _floors = floors;
        _slots = slots;
        _pricing = pricing;
        _bookingSnapshots = bookingSnapshots;
        _revenueGateway = revenueGateway;
    }

    /// <summary>
    /// Computes the manager dashboard snapshot for a parking lot across the requested Vietnam-time date range.
    /// </summary>
    /// <param name="request">Query containing lot identifier and optional inclusive Vietnam start/end dates.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Complete <see cref="LotDashboardDto"/> including live reconciled slot statuses and revenue.</returns>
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

        // Start cross-service gRPC calls concurrently while Parking SQL queries execute sequentially on DbContext.
        var bookingsTask = _bookingSnapshots != null
            ? _bookingSnapshots.GetLiveSlotBookingsAsync(lot.Id, nowUtc, cancellationToken)
            : Task.FromResult<IReadOnlyList<LiveSlotBookingSnapshot>>([]);
        var revenueTask = _revenueGateway != null
            ? _revenueGateway.GetLotRevenueAsync(lot.Id, fromUtc, toUtc, 200, cancellationToken)
            : Task.FromResult<DashboardRevenueDto?>(null);

        var slots = (await _slots.GetSlotsOfLotAsync(lot.Id, null, cancellationToken)).ToList();
        var floors = await _floors.GetByLotAsync(lot.Id, cancellationToken);
        var history = await _slots.GetStatusHistoryOfLotAsync(lot.Id, fromUtc, toUtc, cancellationToken);
        var policy = await _pricing.GetEffectiveAsync(lot.Id, nowUtc, cancellationToken);

        await Task.WhenAll(bookingsTask, revenueTask);

        var bookingStatusBySlotId = BuildLiveBookingStatusMap(bookingsTask.Result, nowUtc);
        var floorStatusById = floors.ToDictionary(f => f.Id, f => f.Status);
        var resolvedSlots = slots
            .Select(s => (
                Slot: s,
                Status: ResolveSlotStatus(
                    s,
                    floorStatusById.GetValueOrDefault(s.FloorId, FloorStatus.Open),
                    bookingStatusBySlotId,
                    nowUtc)))
            .ToList();

        var reconciledCounts = ComputeLotCounts(resolvedSlots);
        var traffic = TrafficStats.From(history, from, to);
        var revenue = revenueTask.Result;

        return new LotDashboardDto(
            lot.Id,
            lot.Name,
            lot.Status.ToString(),
            from.ToString("yyyy-MM-dd"),
            to.ToString("yyyy-MM-dd"),
            LotSlotStatsDto.From(reconciledCounts),
            traffic.CheckIns,
            traffic.CheckOuts,
            traffic.PeakHour,
            traffic.PeakHourCheckIns,
            traffic.AverageParkingMinutes,
            traffic.Hourly,
            traffic.Daily,
            floors.Select(f => FloorOccupancy(f, resolvedSlots)).ToList(),
            SlotTypeUsage(resolvedSlots),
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
            Revenue: revenue,
            RevenueNote: revenue != null ? ParkingLotMessages.RevenueSynced : ParkingLotMessages.RevenuePending,
            AvailableReportYears: revenue?.AvailableYears?.Distinct().OrderByDescending(y => y).ToList(),
            Heatmap: BuildHeatmap(resolvedSlots, traffic));
    }

    /// <summary>
    /// Maps live slot-bound reservations to desired dashboard statuses (Confirmed in window -&gt; Occupied;
    /// upcoming Confirmed or unexpired Pending -&gt; Reserved), letting Occupied take precedence per slot.
    /// </summary>
    /// <param name="bookings">Live booking snapshots returned by Booking Service.</param>
    /// <param name="nowUtc">Evaluation UTC timestamp.</param>
    /// <returns>Dictionary mapping slot ID to reconciled booking <see cref="SlotStatus"/>.</returns>
    private static IReadOnlyDictionary<Guid, SlotStatus> BuildLiveBookingStatusMap(
        IReadOnlyList<LiveSlotBookingSnapshot> bookings,
        DateTime nowUtc)
    {
        var map = new Dictionary<Guid, SlotStatus>();
        foreach (var booking in bookings)
        {
            if (booking.SlotId == Guid.Empty || booking.EndTimeUtc <= nowUtc)
                continue;

            SlotStatus? desired = null;
            if (booking.Status.Equals("Confirmed", StringComparison.OrdinalIgnoreCase))
            {
                desired = booking.StartTimeUtc <= nowUtc ? SlotStatus.Occupied : SlotStatus.Reserved;
            }
            else if (booking.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase) && booking.HoldExpiresAtUtc > nowUtc)
            {
                desired = SlotStatus.Reserved;
            }

            if (!desired.HasValue)
                continue;

            if (!map.ContainsKey(booking.SlotId) || desired.Value == SlotStatus.Occupied)
            {
                map[booking.SlotId] = desired.Value;
            }
        }

        return map;
    }

    /// <summary>
    /// Resolves a slot's effective status by combining floor status, expired-hold cleanup, and live booking overrides.
    /// </summary>
    /// <param name="slot">Persisted parking slot entity.</param>
    /// <param name="floorStatus">Status of the slot's floor.</param>
    /// <param name="bookingStatusBySlotId">Live booking status overrides keyed by slot ID.</param>
    /// <param name="nowUtc">Evaluation UTC timestamp.</param>
    /// <returns>Unified effective <see cref="SlotStatus"/>.</returns>
    private static SlotStatus ResolveSlotStatus(
        ParkingSlot slot,
        FloorStatus floorStatus,
        IReadOnlyDictionary<Guid, SlotStatus> bookingStatusBySlotId,
        DateTime nowUtc)
    {
        var effective = ParkingSlot.EffectiveStatus(slot.Status, floorStatus, slot.ReservedUntil, nowUtc);
        if (effective is SlotStatus.Maintenance or SlotStatus.Unavailable or SlotStatus.Occupied)
        {
            return effective;
        }

        if (bookingStatusBySlotId.TryGetValue(slot.Id, out var bookingStatus))
        {
            if (bookingStatus == SlotStatus.Occupied)
                return SlotStatus.Occupied;
            if (bookingStatus == SlotStatus.Reserved && effective == SlotStatus.Available)
                return SlotStatus.Reserved;
        }

        return effective;
    }

    /// <summary>
    /// Aggregates total and per-status slot counts from reconciled dashboard slot statuses.
    /// </summary>
    /// <param name="resolvedSlots">Slots paired with their resolved effective statuses.</param>
    /// <returns>Aggregated <see cref="LotSlotCounts"/>.</returns>
    private static LotSlotCounts ComputeLotCounts(IReadOnlyList<(ParkingSlot Slot, SlotStatus Status)> resolvedSlots)
    {
        if (resolvedSlots.Count == 0)
            return LotSlotCounts.Empty;

        int available = 0, reserved = 0, occupied = 0, maintenance = 0, unavailable = 0;
        foreach (var (_, status) in resolvedSlots)
        {
            switch (status)
            {
                case SlotStatus.Available: available++; break;
                case SlotStatus.Reserved: reserved++; break;
                case SlotStatus.Occupied: occupied++; break;
                case SlotStatus.Maintenance: maintenance++; break;
                case SlotStatus.Unavailable: unavailable++; break;
            }
        }

        return new LotSlotCounts(resolvedSlots.Count, available, reserved, occupied, maintenance, unavailable);
    }

    /// <summary>
    /// Builds per-floor occupancy breakdown from reconciled slot statuses.
    /// </summary>
    /// <param name="floor">Target floor entity.</param>
    /// <param name="resolvedSlots">Reconciled lot slots.</param>
    /// <returns><see cref="FloorOccupancyDto"/> for the floor.</returns>
    private static FloorOccupancyDto FloorOccupancy(
        ParkingFloor floor,
        IReadOnlyList<(ParkingSlot Slot, SlotStatus Status)> resolvedSlots)
    {
        var statuses = resolvedSlots
            .Where(x => x.Slot.FloorId == floor.Id)
            .Select(x => x.Status)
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

    /// <summary>
    /// Summarizes total and currently in-use (Occupied or Reserved) slot counts grouped by <see cref="SlotType"/>.
    /// </summary>
    /// <param name="resolvedSlots">Reconciled lot slots.</param>
    /// <returns>Read-only list of <see cref="SlotTypeUsageDto"/> entries.</returns>
    private static IReadOnlyList<SlotTypeUsageDto> SlotTypeUsage(
        IReadOnlyList<(ParkingSlot Slot, SlotStatus Status)> resolvedSlots) =>
        Enum.GetValues<SlotType>()
            .Select(type =>
            {
                var ofType = resolvedSlots.Where(x => x.Slot.SlotType.Normalize() == type).ToList();
                var inUse = ofType.Count(x => x.Status is SlotStatus.Occupied or SlotStatus.Reserved);
                return new SlotTypeUsageDto(type.ToString(), ofType.Count, inUse);
            })
            .ToList();

    /// <summary>
    /// Builds combined temporal (7x24 weekday-hourly) and spatial (zone and slot level) heatmap metrics.
    /// </summary>
    /// <param name="resolvedSlots">Live reconciled lot slots.</param>
    /// <param name="traffic">Traffic statistics computed from slot status transition history.</param>
    /// <returns>Constructed <see cref="DashboardHeatmapDto"/>.</returns>
    private static DashboardHeatmapDto BuildHeatmap(
        IReadOnlyList<(ParkingSlot Slot, SlotStatus Status)> resolvedSlots,
        TrafficStats traffic)
    {
        var zones = resolvedSlots
            .GroupBy(x => (x.Slot.FloorId, x.Slot.ZoneId))
            .Select(group =>
            {
                var firstSlot = group.First().Slot;
                var zoneCode = ResolveZoneCode(firstSlot);
                var zoneName = !string.IsNullOrWhiteSpace(firstSlot.Zone?.ZoneName)
                    ? firstSlot.Zone.ZoneName
                    : $"Khu {zoneCode}";

                int available = 0, reserved = 0, occupied = 0, maintenance = 0, unavailable = 0, checkIns = 0;
                foreach (var (slot, status) in group)
                {
                    checkIns += traffic.SlotCheckIns.GetValueOrDefault(slot.Id);
                    switch (status)
                    {
                        case SlotStatus.Available: available++; break;
                        case SlotStatus.Reserved: reserved++; break;
                        case SlotStatus.Occupied: occupied++; break;
                        case SlotStatus.Maintenance: maintenance++; break;
                        case SlotStatus.Unavailable: unavailable++; break;
                    }
                }

                var total = group.Count();
                var rate = total == 0 ? 0 : Math.Round((occupied + reserved) * 100.0 / total, 1);
                return new ZoneHeatmapDto(
                    group.Key.ZoneId,
                    group.Key.FloorId,
                    zoneCode,
                    zoneName,
                    total,
                    available,
                    reserved,
                    occupied,
                    maintenance,
                    unavailable,
                    rate,
                    checkIns);
            })
            .OrderBy(z => z.FloorId)
            .ThenBy(z => z.ZoneCode, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var slotHeatmaps = resolvedSlots
            .OrderBy(x => x.Slot.SlotCode, StringComparer.OrdinalIgnoreCase)
            .Select(x => new SlotHeatmapDto(
                x.Slot.Id,
                x.Slot.FloorId,
                x.Slot.ZoneId,
                x.Slot.SlotCode,
                x.Status.ToString(),
                x.Slot.SlotType.Normalize().ToString(),
                x.Slot.IsNearElevator,
                x.Slot.Row,
                x.Slot.Col,
                traffic.SlotCheckIns.GetValueOrDefault(x.Slot.Id)))
            .ToList();

        return new DashboardHeatmapDto(traffic.WeekdayHourly, zones, slotHeatmaps);
    }

    /// <summary>
    /// Resolves a short zone code from the slot's navigation property or extracts it from <see cref="ParkingSlot.SlotCode"/> when the zone entity is absent.
    /// </summary>
    /// <param name="slot">Parking slot entity.</param>
    /// <returns>Uppercase zone code.</returns>
    private static string ResolveZoneCode(ParkingSlot slot)
    {
        if (!string.IsNullOrWhiteSpace(slot.Zone?.ZoneCode))
            return slot.Zone.ZoneCode;

        var parts = slot.SlotCode.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2)
        {
            var token = new string(parts[1].TakeWhile(char.IsLetter).ToArray());
            if (!string.IsNullOrWhiteSpace(token))
                return token.ToUpperInvariant();
        }

        return "Z";
    }

    /// <summary>Check-ins / check-outs per hour and day, peak hour, average parking time, and heatmap matrices from the status history.</summary>
    private sealed record TrafficStats(
        int CheckIns,
        int CheckOuts,
        int? PeakHour,
        int PeakHourCheckIns,
        double? AverageParkingMinutes,
        IReadOnlyList<HourlyTrafficDto> Hourly,
        IReadOnlyList<DailyTrafficDto> Daily,
        IReadOnlyList<WeekdayHeatmapRowDto> WeekdayHourly,
        IReadOnlyDictionary<Guid, int> SlotCheckIns)
    {
        /// <summary>
        /// Computes Vietnam-time hourly/daily check-in and check-out series, peak hour, mean stay duration,
        /// 7x24 weekday-hourly matrix, and per-slot check-in counts from slot status transitions.
        /// </summary>
        /// <param name="history">Ordered slot status history entries within [<paramref name="from"/>, <paramref name="to"/>].</param>
        /// <param name="from">Inclusive Vietnam start date.</param>
        /// <param name="to">Inclusive Vietnam end date.</param>
        /// <returns>Aggregated <see cref="TrafficStats"/>.</returns>
        public static TrafficStats From(IReadOnlyList<SlotStatusHistory> history, DateOnly from, DateOnly to)
        {
            var hourlyIn = new int[24];
            var hourlyOut = new int[24];
            var weekdayHourly = Enumerable.Range(0, 7).Select(_ => new int[24]).ToArray();
            var slotCheckIns = new Dictionary<Guid, int>();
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
                    var isoWeekday = ((int)local.DayOfWeek + 6) % 7;
                    weekdayHourly[isoWeekday][local.Hour]++;
                    slotCheckIns[change.SlotId] = slotCheckIns.GetValueOrDefault(change.SlotId) + 1;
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

            var weekdayRows = Enumerable.Range(0, 7)
                .Select(d => new WeekdayHeatmapRowDto(d, weekdayHourly[d]))
                .ToList();

            return new TrafficStats(
                checkIns,
                hourlyOut.Sum(),
                peakHour,
                peakCount,
                durations.Count == 0 ? null : Math.Round(durations.Average(), 1),
                Enumerable.Range(0, 24).Select(h => new HourlyTrafficDto(h, hourlyIn[h], hourlyOut[h])).ToList(),
                daily,
                weekdayRows,
                slotCheckIns);
        }
    }
}
