using System.Globalization;
using SmartParking.Shared.Pricing;

namespace SmartParking.Booking.Tests.Pricing;

/// <summary>
/// Which grace setting a table row is defined for. Booking has no grace, Session has 15 minutes; rows whose stay is
/// longer than the grace give the same numbers in both.
/// </summary>
public enum GraceMode
{
    /// <summary>Same result with and without grace.</summary>
    Both,

    /// <summary>Only meaningful with grace on (the Session column).</summary>
    WithGraceOnly,

    /// <summary>Only meaningful with grace off (the Booking column).</summary>
    WithoutGraceOnly
}

/// <summary>
/// One display line the calculator must produce (contract 1.9, column "Dòng hiển thị").
/// </summary>
/// <param name="Kind">Peak or Occupancy.</param>
/// <param name="StartUtc">Start of the first attributed minute.</param>
/// <param name="EndUtc">End of the last attributed minute.</param>
/// <param name="ScheduleStart">Configured window start, "HH:mm"; null for Occupancy.</param>
/// <param name="ScheduleEnd">Configured window end, "HH:mm"; null for Occupancy.</param>
/// <param name="Minutes">Attributed minutes.</param>
/// <param name="Multiplier">Effective multiplier.</param>
/// <param name="Amount">Amount in whole VND.</param>
public sealed record ExpectedLine(
    PeakLineKind Kind,
    DateTime StartUtc,
    DateTime EndUtc,
    string? ScheduleStart,
    string? ScheduleEnd,
    int Minutes,
    decimal Multiplier,
    long Amount);

/// <summary>
/// One row of the expected-values table of the contract (section 1.9). The numbers were worked out by hand in the
/// contract and cross-checked with an independent reference script before they were written here.
/// </summary>
public sealed record SegmentedCase
{
    /// <summary>Row number in the contract table, for example "1" or "18b".</summary>
    public required string Id { get; init; }

    /// <summary>Entry instant, UTC.</summary>
    public required DateTime EntryUtc { get; init; }

    /// <summary>Exit instant, UTC.</summary>
    public required DateTime ExitUtc { get; init; }

    /// <summary>Peak windows sent with the stay.</summary>
    public IReadOnlyList<PeakWindowSpec> Windows { get; init; } = [];

    /// <summary>Nearly-full multiplier; 1.0 for bookings and booked slots.</summary>
    public decimal OccupancyMultiplier { get; init; } = 1.0m;

    /// <summary>Lot cap passed to the calculator.</summary>
    public decimal MaxMultiplier { get; init; } = 1.5m;

    /// <summary>Which grace setting the row applies to.</summary>
    public GraceMode Grace { get; init; } = GraceMode.Both;

    /// <summary>Base tariff; the grace flag is overridden per run.</summary>
    public TariffSpec Tariff { get; init; } = TariffSpec.Default;

    /// <summary>Real minutes, rounded up.</summary>
    public int ExpectedRaw { get; init; }

    /// <summary>Minutes after rounding.</summary>
    public int ExpectedBilled { get; init; }

    /// <summary>Base time fee of the whole stay.</summary>
    public long ExpectedBase { get; init; }

    /// <summary>Winning raw surcharge before rounding up to 1.000.</summary>
    public long ExpectedSurchargeRaw { get; init; }

    /// <summary>Surcharge rounded up to a multiple of 1.000.</summary>
    public long ExpectedSurcharge { get; init; }

    /// <summary>Length of the winning prefix (0 when no surcharge).</summary>
    public int ExpectedBasis { get; init; }

    /// <summary>Overnight periods.</summary>
    public int ExpectedOvernightPeriods { get; init; }

    /// <summary>Grand total.</summary>
    public long ExpectedTotal { get; init; }

    /// <summary>Whether the stay is inside the grace period (everything 0).</summary>
    public bool ExpectedGrace { get; init; }

    /// <summary>Display lines of the winning prefix, in order.</summary>
    public IReadOnlyList<ExpectedLine> ExpectedLines { get; init; } = [];

    /// <summary>Rounded surcharge of each block of the winning prefix, when the contract spells them out.</summary>
    public IReadOnlyList<long>? ExpectedSurchargeBlocks { get; init; }

    /// <summary>Overnight fee implied by the periods and the tariff.</summary>
    public long ExpectedOvernightFee => ExpectedOvernightPeriods * Tariff.OvernightFee;

    /// <summary>Row id, for test output.</summary>
    /// <returns>The row id.</returns>
    public override string ToString() => Id;
}

/// <summary>
/// The shared data set of the time-segmented peak pricing tests. The same file is compiled into the Booking and the
/// Session test projects (sonar excludes the Shared.* projects from coverage, so the tests live in the services).
/// Dates are Vietnam time (UTC+7): Fri 20/11/2026, Sat 21/11, Sun 22/11, Mon 23/11, Tue 24/11, Wed 25/11, Thu 26/11.
/// </summary>
public static class SegmentedPricingCases
{
    /// <summary>Monday to Friday as ISO day numbers.</summary>
    public static readonly int[] Weekdays = [1, 2, 3, 4, 5];

    /// <summary>K1: 17:00-19:00 Monday-Friday x1.2.</summary>
    public static readonly PeakWindowSpec K1 = Window("17:00", "19:00", Weekdays, 1.2m);

    /// <summary>K2: 07:00-09:00 Monday-Friday x1.2.</summary>
    public static readonly PeakWindowSpec K2 = Window("07:00", "09:00", Weekdays, 1.2m);

    /// <summary>K3: 10:00-11:00 Monday-Friday x1.5.</summary>
    public static readonly PeakWindowSpec K3 = Window("10:00", "11:00", Weekdays, 1.5m);

    /// <summary>Tariff of a free lot: every price 0 (Q7).</summary>
    public static readonly TariffSpec FreeTariff = TariffSpec.Default with
    {
        FirstBlockPrice = 0,
        HourlyPrice = 0,
        ExtendedBlockPrice = 0,
        OvernightFee = 0
    };

    /// <summary>All rows of the table, in contract order.</summary>
    public static readonly IReadOnlyList<SegmentedCase> All = BuildAll();

    /// <summary>
    /// Converts a Vietnam wall-clock time of November 2026 to UTC.
    /// </summary>
    /// <param name="day">Day of November 2026.</param>
    /// <param name="hour">Hour, 0-23.</param>
    /// <param name="minute">Minute.</param>
    /// <param name="second">Second.</param>
    /// <returns>The same instant as a UTC <see cref="DateTime"/>.</returns>
    public static DateTime Vn(int day, int hour, int minute, int second = 0) =>
        new DateTime(2026, 11, day, hour, minute, second, DateTimeKind.Utc).AddHours(-7);

    /// <summary>
    /// Builds a peak window from "HH:mm" texts and ISO day numbers.
    /// </summary>
    /// <param name="start">Window start, "HH:mm".</param>
    /// <param name="end">Window end, "HH:mm".</param>
    /// <param name="isoDays">ISO days the window starts on (1 = Monday, 7 = Sunday).</param>
    /// <param name="multiplier">Window multiplier.</param>
    /// <returns>The window.</returns>
    public static PeakWindowSpec Window(string start, string end, IEnumerable<int> isoDays, decimal multiplier) =>
        new(
            TimeOnly.ParseExact(start, "HH:mm", CultureInfo.InvariantCulture),
            TimeOnly.ParseExact(end, "HH:mm", CultureInfo.InvariantCulture),
            isoDays.Select(d => d == 7 ? DayOfWeek.Sunday : (DayOfWeek)d),
            multiplier);

    /// <summary>
    /// Table rows that have a (row, grace) combination to run: both settings, or the one the row is defined for.
    /// </summary>
    /// <returns>Rows of (id, graceEnabled) for xUnit.</returns>
    public static IEnumerable<object[]> RowIds()
    {
        foreach (var c in All)
        {
            if (c.Grace != GraceMode.WithoutGraceOnly)
            {
                yield return [c.Id, true];
            }

            if (c.Grace != GraceMode.WithGraceOnly)
            {
                yield return [c.Id, false];
            }
        }
    }

    /// <summary>
    /// Rows that a booking can price: no grace and no nearly-full surcharge.
    /// </summary>
    /// <returns>Rows of (id) for xUnit.</returns>
    public static IEnumerable<object[]> BookingRowIds() =>
        All.Where(c => c.Grace != GraceMode.WithGraceOnly && c.OccupancyMultiplier == 1.0m).Select(c => new object[] { c.Id });

    /// <summary>
    /// Rows that Session prices with its 15-minute grace.
    /// </summary>
    /// <returns>Rows of (id) for xUnit.</returns>
    public static IEnumerable<object[]> SessionRowIds() =>
        All.Where(c => c.Grace != GraceMode.WithoutGraceOnly).Select(c => new object[] { c.Id });

    /// <summary>
    /// Finds a table row.
    /// </summary>
    /// <param name="id">Row id.</param>
    /// <returns>The row.</returns>
    public static SegmentedCase Get(string id) => All.Single(c => c.Id == id);

    /// <summary>
    /// Builds a Peak display line.
    /// </summary>
    /// <param name="startUtc">First attributed minute start.</param>
    /// <param name="endUtc">Last attributed minute end.</param>
    /// <param name="scheduleStart">Configured window start.</param>
    /// <param name="scheduleEnd">Configured window end.</param>
    /// <param name="minutes">Attributed minutes.</param>
    /// <param name="multiplier">Effective multiplier.</param>
    /// <param name="amount">Amount in VND.</param>
    /// <returns>The expected line.</returns>
    private static ExpectedLine Peak(
        DateTime startUtc, DateTime endUtc, string scheduleStart, string scheduleEnd, int minutes, decimal multiplier, long amount) =>
        new(PeakLineKind.Peak, startUtc, endUtc, scheduleStart, scheduleEnd, minutes, multiplier, amount);

    /// <summary>
    /// Builds an Occupancy display line.
    /// </summary>
    /// <param name="startUtc">First attributed minute start.</param>
    /// <param name="endUtc">Last attributed minute end.</param>
    /// <param name="minutes">Attributed minutes.</param>
    /// <param name="multiplier">Effective multiplier.</param>
    /// <param name="amount">Amount in VND.</param>
    /// <returns>The expected line.</returns>
    private static ExpectedLine Occupancy(DateTime startUtc, DateTime endUtc, int minutes, decimal multiplier, long amount) =>
        new(PeakLineKind.Occupancy, startUtc, endUtc, null, null, minutes, multiplier, amount);

    /// <summary>
    /// Builds every row of the contract table (1.9).
    /// </summary>
    /// <returns>The rows.</returns>
    private static IReadOnlyList<SegmentedCase> BuildAll() =>
    [
        // 1: Mon 16:45-18:45, K1. The first 15 minutes are outside the window, 105 minutes inside.
        new SegmentedCase
        {
            Id = "1", EntryUtc = Vn(23, 16, 45), ExitUtc = Vn(23, 18, 45), Windows = [K1],
            ExpectedRaw = 120, ExpectedBilled = 120, ExpectedBase = 40_000, ExpectedSurchargeRaw = 7_000, ExpectedSurcharge = 7_000,
            ExpectedBasis = 120, ExpectedTotal = 47_000, ExpectedSurchargeBlocks = [5_000, 2_000],
            ExpectedLines = [Peak(Vn(23, 17, 0), Vn(23, 18, 45), "17:00", "19:00", 105, 1.2m, 7_000)]
        },

        // 2: Mon 17:00-19:00, K1: the whole stay is inside the window.
        new SegmentedCase
        {
            Id = "2", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 19, 0), Windows = [K1],
            ExpectedRaw = 120, ExpectedBilled = 120, ExpectedBase = 40_000, ExpectedSurchargeRaw = 8_000, ExpectedSurcharge = 8_000,
            ExpectedBasis = 120, ExpectedTotal = 48_000, ExpectedSurchargeBlocks = [6_000, 2_000],
            ExpectedLines = [Peak(Vn(23, 17, 0), Vn(23, 19, 0), "17:00", "19:00", 120, 1.2m, 8_000)]
        },

        // 3: Mon 16:45-19:30: the 135-minute mark wins, staying longer never lowers the surcharge.
        new SegmentedCase
        {
            Id = "3", EntryUtc = Vn(23, 16, 45), ExitUtc = Vn(23, 19, 30), Windows = [K1],
            ExpectedRaw = 165, ExpectedBilled = 165, ExpectedBase = 50_000, ExpectedSurchargeRaw = 7_000, ExpectedSurcharge = 7_000,
            ExpectedBasis = 135, ExpectedTotal = 57_000, ExpectedSurchargeBlocks = [5_000, 2_000],
            ExpectedLines = [Peak(Vn(23, 17, 0), Vn(23, 19, 0), "17:00", "19:00", 120, 1.2m, 7_000)]
        },

        // 4: Mon 13:00-15:00: no minute inside the window.
        new SegmentedCase
        {
            Id = "4", EntryUtc = Vn(23, 13, 0), ExitUtc = Vn(23, 15, 0), Windows = [K1],
            ExpectedRaw = 120, ExpectedBilled = 120, ExpectedBase = 40_000, ExpectedTotal = 40_000
        },

        // 5: Mon 08:00 -> Tue 08:00 (1440'), K1 + K2: ties at 1425 and 1440, the longer mark wins.
        new SegmentedCase
        {
            Id = "5", EntryUtc = Vn(23, 8, 0), ExitUtc = Vn(24, 8, 0), Windows = [K1, K2],
            ExpectedRaw = 1440, ExpectedBilled = 1440, ExpectedBase = 260_000, ExpectedSurchargeRaw = 11_000, ExpectedSurcharge = 11_000,
            ExpectedBasis = 1440, ExpectedOvernightPeriods = 1, ExpectedTotal = 321_000,
            ExpectedLines =
            [
                Peak(Vn(23, 8, 0), Vn(23, 9, 0), "07:00", "09:00", 60, 1.2m, 4_000),
                Peak(Vn(23, 17, 0), Vn(23, 19, 0), "17:00", "19:00", 120, 1.2m, 4_000),
                Peak(Vn(24, 7, 0), Vn(24, 8, 0), "07:00", "09:00", 60, 1.2m, 3_000)
            ]
        },

        // 6: Mon 08:00 -> Tue 10:00 (26h = 1560'): the 1500 mark (a whole extended block inside K2) wins.
        new SegmentedCase
        {
            Id = "6", EntryUtc = Vn(23, 8, 0), ExitUtc = Vn(24, 10, 0), Windows = [K1, K2],
            ExpectedRaw = 1560, ExpectedBilled = 1560, ExpectedBase = 335_000, ExpectedSurchargeRaw = 26_000, ExpectedSurcharge = 26_000,
            ExpectedBasis = 1500, ExpectedOvernightPeriods = 1, ExpectedTotal = 411_000,
            ExpectedLines =
            [
                Peak(Vn(23, 8, 0), Vn(23, 9, 0), "07:00", "09:00", 60, 1.2m, 4_000),
                Peak(Vn(23, 17, 0), Vn(23, 19, 0), "17:00", "19:00", 120, 1.2m, 4_000),
                Peak(Vn(24, 7, 0), Vn(24, 9, 0), "07:00", "09:00", 120, 1.2m, 18_000)
            ]
        },

        // 7: Mon 08:00 -> Tue 14:00 (30h = 1800'): same surcharge and total as row 6 (never decreases).
        new SegmentedCase
        {
            Id = "7", EntryUtc = Vn(23, 8, 0), ExitUtc = Vn(24, 14, 0), Windows = [K1, K2],
            ExpectedRaw = 1800, ExpectedBilled = 1800, ExpectedBase = 335_000, ExpectedSurchargeRaw = 26_000, ExpectedSurcharge = 26_000,
            ExpectedBasis = 1500, ExpectedOvernightPeriods = 1, ExpectedTotal = 411_000,
            ExpectedLines =
            [
                Peak(Vn(23, 8, 0), Vn(23, 9, 0), "07:00", "09:00", 60, 1.2m, 4_000),
                Peak(Vn(23, 17, 0), Vn(23, 19, 0), "17:00", "19:00", 120, 1.2m, 4_000),
                Peak(Vn(24, 7, 0), Vn(24, 9, 0), "07:00", "09:00", 120, 1.2m, 18_000)
            ]
        },

        // 8a: Session, 15 minutes exactly: inside the grace, everything 0.
        new SegmentedCase
        {
            Id = "8a", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 17, 15), Windows = [K1], Grace = GraceMode.WithGraceOnly,
            ExpectedRaw = 15, ExpectedBilled = 15, ExpectedGrace = true
        },

        // 8b: Session, 15 min 1 s: 16 raw minutes, billed 30, the grace is over.
        new SegmentedCase
        {
            Id = "8b", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 17, 15, 1), Windows = [K1],
            ExpectedRaw = 16, ExpectedBilled = 30, ExpectedBase = 30_000, ExpectedSurchargeRaw = 6_000, ExpectedSurcharge = 6_000,
            ExpectedBasis = 30, ExpectedTotal = 36_000,
            ExpectedLines = [Peak(Vn(23, 17, 0), Vn(23, 17, 30), "17:00", "19:00", 30, 1.2m, 6_000)]
        },

        // 8c: Booking, 15 minutes: no grace, billed 15.
        new SegmentedCase
        {
            Id = "8c", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 17, 15), Windows = [K1], Grace = GraceMode.WithoutGraceOnly,
            ExpectedRaw = 15, ExpectedBilled = 15, ExpectedBase = 30_000, ExpectedSurchargeRaw = 6_000, ExpectedSurcharge = 6_000,
            ExpectedBasis = 15, ExpectedTotal = 36_000,
            ExpectedLines = [Peak(Vn(23, 17, 0), Vn(23, 17, 15), "17:00", "19:00", 15, 1.2m, 6_000)]
        },

        // 9: free lot (every price 0): nothing to scale (Q7).
        new SegmentedCase
        {
            Id = "9", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 19, 0), Windows = [K1], Tariff = FreeTariff,
            ExpectedRaw = 120, ExpectedBilled = 120
        },

        // 10: Mon 08:00-11:00, K2 x1.2 + K3 x1.5: the 165 and 180 marks tie, the longer one wins.
        new SegmentedCase
        {
            Id = "10", EntryUtc = Vn(23, 8, 0), ExitUtc = Vn(23, 11, 0), Windows = [K2, K3],
            ExpectedRaw = 180, ExpectedBilled = 180, ExpectedBase = 50_000, ExpectedSurchargeRaw = 11_500, ExpectedSurcharge = 12_000,
            ExpectedBasis = 180, ExpectedTotal = 62_000,
            ExpectedLines =
            [
                Peak(Vn(23, 8, 0), Vn(23, 9, 0), "07:00", "09:00", 60, 1.2m, 4_000),
                Peak(Vn(23, 10, 0), Vn(23, 11, 0), "10:00", "11:00", 60, 1.5m, 8_000)
            ]
        },

        // 11: overlapping windows A 17-19 x1.2 and B 18-20 x1.4: the higher one counts per minute.
        new SegmentedCase
        {
            Id = "11", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 20, 0),
            Windows = [Window("17:00", "19:00", Weekdays, 1.2m), Window("18:00", "20:00", Weekdays, 1.4m)],
            ExpectedRaw = 180, ExpectedBilled = 180, ExpectedBase = 50_000, ExpectedSurchargeRaw = 16_000, ExpectedSurcharge = 16_000,
            ExpectedBasis = 180, ExpectedTotal = 66_000,
            ExpectedLines =
            [
                Peak(Vn(23, 17, 0), Vn(23, 18, 0), "17:00", "19:00", 60, 1.2m, 4_000),
                Peak(Vn(23, 18, 0), Vn(23, 20, 0), "18:00", "20:00", 120, 1.4m, 12_000)
            ]
        },

        // 12: Session walk-in, nearly full x1.3 on top of K1 x1.2: x1.3 for every minute, two display lines.
        new SegmentedCase
        {
            Id = "12", EntryUtc = Vn(23, 16, 45), ExitUtc = Vn(23, 18, 45), Windows = [K1], OccupancyMultiplier = 1.3m,
            ExpectedRaw = 120, ExpectedBilled = 120, ExpectedBase = 40_000, ExpectedSurchargeRaw = 12_000, ExpectedSurcharge = 12_000,
            ExpectedBasis = 120, ExpectedTotal = 52_000, ExpectedSurchargeBlocks = [9_000, 3_000],
            ExpectedLines =
            [
                Peak(Vn(23, 17, 0), Vn(23, 18, 45), "17:00", "19:00", 105, 1.2m, 7_000),
                Occupancy(Vn(23, 16, 45), Vn(23, 18, 45), 120, 1.3m, 5_000)
            ]
        },

        // 13: Saturday 17:00-19:00: K1 is Monday-Friday only.
        new SegmentedCase
        {
            Id = "13", EntryUtc = Vn(21, 17, 0), ExitUtc = Vn(21, 19, 0), Windows = [K1],
            ExpectedRaw = 120, ExpectedBilled = 120, ExpectedBase = 40_000, ExpectedTotal = 40_000
        },

        // 14a: Fri 23:00 -> Sat 01:00, window 22:00-02:00 Mon-Fri belongs to Friday.
        new SegmentedCase
        {
            Id = "14a", EntryUtc = Vn(20, 23, 0), ExitUtc = Vn(21, 1, 0), Windows = [Window("22:00", "02:00", Weekdays, 1.2m)],
            ExpectedRaw = 120, ExpectedBilled = 120, ExpectedBase = 40_000, ExpectedSurchargeRaw = 8_000, ExpectedSurcharge = 8_000,
            ExpectedBasis = 120, ExpectedOvernightPeriods = 1, ExpectedTotal = 98_000,
            ExpectedLines = [Peak(Vn(20, 23, 0), Vn(21, 1, 0), "22:00", "02:00", 120, 1.2m, 8_000)]
        },

        // 14b: Sun 23:00 -> Mon 01:00: Sunday is not a window day, so 00:00-01:00 Monday is outside.
        new SegmentedCase
        {
            Id = "14b", EntryUtc = Vn(22, 23, 0), ExitUtc = Vn(23, 1, 0), Windows = [Window("22:00", "02:00", Weekdays, 1.2m)],
            ExpectedRaw = 120, ExpectedBilled = 120, ExpectedBase = 40_000, ExpectedOvernightPeriods = 1, ExpectedTotal = 90_000
        },

        // 14c: Thu 01:00-03:00: 01:00-02:00 belongs to the window that started on Wednesday.
        new SegmentedCase
        {
            Id = "14c", EntryUtc = Vn(26, 1, 0), ExitUtc = Vn(26, 3, 0), Windows = [Window("22:00", "02:00", Weekdays, 1.2m)],
            ExpectedRaw = 120, ExpectedBilled = 120, ExpectedBase = 40_000, ExpectedSurchargeRaw = 6_000, ExpectedSurcharge = 6_000,
            ExpectedBasis = 60, ExpectedOvernightPeriods = 1, ExpectedTotal = 96_000,
            ExpectedLines = [Peak(Vn(26, 1, 0), Vn(26, 2, 0), "22:00", "02:00", 60, 1.2m, 6_000)]
        },

        // 15: Mon 17:00-18:30, window 17:10-18:20: odd minutes; the 75 mark wins.
        new SegmentedCase
        {
            Id = "15", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 18, 30), Windows = [Window("17:10", "18:20", Weekdays, 1.2m)],
            ExpectedRaw = 90, ExpectedBilled = 90, ExpectedBase = 30_000, ExpectedSurchargeRaw = 5_200, ExpectedSurcharge = 6_000,
            ExpectedBasis = 75, ExpectedTotal = 36_000,
            ExpectedLines = [Peak(Vn(23, 17, 10), Vn(23, 18, 15), "17:10", "18:20", 65, 1.2m, 6_000)]
        },

        // 16: lot cap 1.3, the window is sent x1.5: the cap wins.
        new SegmentedCase
        {
            Id = "16", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 19, 0), Windows = [Window("17:00", "19:00", Weekdays, 1.5m)],
            MaxMultiplier = 1.3m,
            ExpectedRaw = 120, ExpectedBilled = 120, ExpectedBase = 40_000, ExpectedSurchargeRaw = 12_000, ExpectedSurcharge = 12_000,
            ExpectedBasis = 120, ExpectedTotal = 52_000,
            ExpectedLines = [Peak(Vn(23, 17, 0), Vn(23, 19, 0), "17:00", "19:00", 120, 1.3m, 12_000)]
        },

        // 17: Session 16:59:30 -> 17:29:30: seconds are kept, minute 0 (starting 16:59:30) is outside the window.
        new SegmentedCase
        {
            Id = "17", EntryUtc = Vn(23, 16, 59, 30), ExitUtc = Vn(23, 17, 29, 30), Windows = [K1],
            ExpectedRaw = 30, ExpectedBilled = 30, ExpectedBase = 30_000, ExpectedSurchargeRaw = 5_800, ExpectedSurcharge = 6_000,
            ExpectedBasis = 30, ExpectedTotal = 36_000,
            ExpectedLines = [Peak(Vn(23, 17, 0, 30), Vn(23, 17, 29, 30), "17:00", "19:00", 29, 1.2m, 6_000)]
        },

        // 18a: Mon 17:00-19:15: the 120 mark beats the 135 mark.
        new SegmentedCase
        {
            Id = "18a", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 19, 15), Windows = [K1],
            ExpectedRaw = 135, ExpectedBilled = 135, ExpectedBase = 40_000, ExpectedSurchargeRaw = 8_000, ExpectedSurcharge = 8_000,
            ExpectedBasis = 120, ExpectedTotal = 48_000,
            ExpectedLines = [Peak(Vn(23, 17, 0), Vn(23, 19, 0), "17:00", "19:00", 120, 1.2m, 8_000)]
        },

        // 18b: Mon 17:00-19:30: still 48.000 (the old rule gave 47.000).
        new SegmentedCase
        {
            Id = "18b", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 19, 30), Windows = [K1],
            ExpectedRaw = 150, ExpectedBilled = 150, ExpectedBase = 40_000, ExpectedSurchargeRaw = 8_000, ExpectedSurcharge = 8_000,
            ExpectedBasis = 120, ExpectedTotal = 48_000,
            ExpectedLines = [Peak(Vn(23, 17, 0), Vn(23, 19, 0), "17:00", "19:00", 120, 1.2m, 8_000)]
        },

        // 18c: Mon 17:00-19:45: the base fee grows to 50.000, the surcharge stays 8.000.
        new SegmentedCase
        {
            Id = "18c", EntryUtc = Vn(23, 17, 0), ExitUtc = Vn(23, 19, 45), Windows = [K1],
            ExpectedRaw = 165, ExpectedBilled = 165, ExpectedBase = 50_000, ExpectedSurchargeRaw = 8_000, ExpectedSurcharge = 8_000,
            ExpectedBasis = 120, ExpectedTotal = 58_000,
            ExpectedLines = [Peak(Vn(23, 17, 0), Vn(23, 19, 0), "17:00", "19:00", 120, 1.2m, 8_000)]
        }
    ];
}
