namespace SmartParking.Shared.Pricing;

/// <summary>Kind of a billing block.</summary>
public enum FeeBlockKind
{
    /// <summary>The first block (90 minutes by default).</summary>
    FirstBlock,

    /// <summary>One hour after the first block, up to 24 hours.</summary>
    Hourly,

    /// <summary>One extended block beyond 24 hours (12 hours by default).</summary>
    Extended
}

/// <summary>
/// One billing block on a timeline starting at entry.
/// </summary>
/// <param name="Kind">Block kind.</param>
/// <param name="StartUtc">Block start (Kind = Utc).</param>
/// <param name="EndUtc">Block end after the cut; may be later than the real exit (rounding).</param>
/// <param name="Minutes">Length after the cut.</param>
/// <param name="Price">Full block price, whole VND.</param>
/// <param name="Surcharge">Peak surcharge of the block rounded to 1 VND; always 0 in <see cref="FeeBreakdown.Blocks"/>.</param>
public sealed record FeeBlock(
    FeeBlockKind Kind,
    DateTime StartUtc,
    DateTime EndUtc,
    int Minutes,
    long Price,
    long Surcharge);

/// <summary>Kind of a surcharge display line.</summary>
public enum PeakLineKind
{
    /// <summary>Time inside a peak window.</summary>
    Peak,

    /// <summary>Nearly-full surcharge locked at entry (whole stay).</summary>
    Occupancy
}

/// <summary>
/// Display line: the surcharge of one window occurrence, or the nearly-full surcharge.
/// </summary>
/// <param name="Kind">Peak or Occupancy.</param>
/// <param name="WindowStartUtc">Start of the first minute attributed to this line (in the winning prefix).</param>
/// <param name="WindowEndUtc">End of the last attributed minute.</param>
/// <param name="ScheduleStart">Configured window start (Peak); null for Occupancy.</param>
/// <param name="ScheduleEnd">Configured window end (Peak); null for Occupancy.</param>
/// <param name="Minutes">Attributed minutes.</param>
/// <param name="Multiplier">Effective multiplier of the window / of occupancy (2 dp, capped).</param>
/// <param name="Amount">Whole VND; the amounts of all lines add up to <see cref="FeeBreakdown.PeakSurcharge"/>.</param>
public sealed record PeakLine(
    PeakLineKind Kind,
    DateTime WindowStartUtc,
    DateTime WindowEndUtc,
    TimeOnly? ScheduleStart,
    TimeOnly? ScheduleEnd,
    int Minutes,
    decimal Multiplier,
    long Amount);

/// <summary>
/// Fee of a stay split into its parts (whole VND).
/// </summary>
/// <param name="RawMinutes">Real minutes rounded up, at least 1; 0 for <see cref="Zero"/>.</param>
/// <param name="BilledMinutes">Raw minutes rounded up to the rounding step; equal to raw when grace applied.</param>
/// <param name="GraceApplied">Whether the stay is inside the grace period (everything 0).</param>
/// <param name="Blocks">Blocks of the full stay (price only); empty when grace / zero.</param>
/// <param name="BaseTimeFee">Sum of the block prices (the fee without any peak surcharge).</param>
/// <param name="SurchargeBasisMinutes">Length of the winning prefix (0 when no surcharge).</param>
/// <param name="SurchargeBlocks">Blocks of the winning prefix with their rounded surcharge.</param>
/// <param name="PeakLines">Display lines of the winning prefix; empty when no surcharge.</param>
/// <param name="PeakSurchargeBeforeRounding">Largest prefix surcharge, before rounding up to 1.000.</param>
/// <param name="PeakSurcharge">Surcharge rounded up to a multiple of 1.000.</param>
/// <param name="PeakMinutes">Sum of the minutes of the Peak lines.</param>
/// <param name="OvernightPeriods">Overnight periods the real stay touches.</param>
/// <param name="OvernightFee">Overnight periods × the tariff's overnight fee; never multiplied.</param>
/// <param name="Total">Base time fee + peak surcharge + overnight fee.</param>
public sealed record FeeBreakdown(
    int RawMinutes,
    int BilledMinutes,
    bool GraceApplied,
    IReadOnlyList<FeeBlock> Blocks,
    long BaseTimeFee,
    int SurchargeBasisMinutes,
    IReadOnlyList<FeeBlock> SurchargeBlocks,
    IReadOnlyList<PeakLine> PeakLines,
    long PeakSurchargeBeforeRounding,
    long PeakSurcharge,
    int PeakMinutes,
    int OvernightPeriods,
    long OvernightFee,
    long Total)
{
    /// <summary>Time-based fee: base time fee plus the peak surcharge (overnight excluded).</summary>
    public long TimeFee => BaseTimeFee + PeakSurcharge;

    /// <summary>Every number 0, lists empty, grace not applied (exit not after entry).</summary>
    public static FeeBreakdown Zero { get; } = new(0, 0, false, [], 0, 0, [], [], 0, 0, 0, 0, 0, 0);
}
