namespace SmartParking.Shared.Pricing;

/// <summary>
/// Parking fee with peak hours billed by time segment (US-6.2, contract 2026-11-20 v3): only the minutes inside a peak
/// window are scaled, block by block; the surcharge is the largest one over every 15-minute mark of the stay, so
/// staying longer never lowers it. One implementation for Booking (no grace) and Session (grace).
/// Cost is bounded (SEC-SEG-01/07): peak windows are evaluated on at most <see cref="MaxBilledMinutes"/> minutes, and
/// stays longer than <see cref="MaxStayMinutes"/> (or instants at the edges of <see cref="DateTime"/>) are clamped
/// instead of throwing, so a forgotten car can always leave and garbage input never crashes the caller.
/// </summary>
public static class SegmentedFeeCalculator
{
    /// <summary>System-wide ceiling (BR-PAY-05). Keep equal to Parking UpdatePricingCommandValidator.MaxMultiplier.</summary>
    public const decimal AbsoluteMaxMultiplier = 1.5m;

    /// <summary>Minutes of one hourly block.</summary>
    public const int HourMinutes = 60;

    /// <summary>Minutes of one day; hourly blocks stop there and extended blocks start.</summary>
    public const int DayMinutes = 1440;

    /// <summary>
    /// Longest part of a stay whose minutes are checked against peak windows: 400 days. Beyond it the base fee and the
    /// overnight fee still count the whole stay, but no further peak surcharge is added (memory and time stay bounded,
    /// about 16 bytes per minute).
    /// </summary>
    public const int MaxBilledMinutes = 400 * DayMinutes;

    /// <summary>
    /// Longest stay the calculator bills: 100 years. A longer interval can only come from invalid input (callers
    /// validate their own limits); it is billed as this length instead of overflowing.
    /// </summary>
    public const int MaxStayMinutes = 100 * 365 * DayMinutes;

    private const long TicksPerMinute = TimeSpan.TicksPerMinute;
    private const int MaxRoundingMinutes = DayMinutes;
    private const int MaxExtendedBlockMinutes = 7 * DayMinutes;
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    // Leaves room for the +7h Vietnam offset, rounding and the overnight day loop at both ends of DateTime
    private static readonly DateTime MinInstant = DateTime.SpecifyKind(DateTime.MinValue.AddDays(3), DateTimeKind.Utc);
    private static readonly DateTime MaxInstant = DateTime.SpecifyKind(DateTime.MaxValue.AddDays(-3), DateTimeKind.Utc);

    /// <summary>
    /// Calculates the fee of a stay. Never throws for extreme instants: times are clamped to
    /// [0001-01-04, 9999-12-28] and stays to <see cref="MaxStayMinutes"/>.
    /// </summary>
    /// <param name="entryUtc">Entry (or booking start), UTC; Unspecified is read as UTC, Local is converted.</param>
    /// <param name="exitUtc">Exit (or booking end), UTC.</param>
    /// <param name="tariff">Base tariff.</param>
    /// <param name="peakWindows">Peak windows; null or empty = none.</param>
    /// <param name="occupancyMultiplier">Nearly-full multiplier for the whole stay; 1.0 for bookings and booked slots.</param>
    /// <param name="maxMultiplier">Lot cap; below 1.0 (missing) = <see cref="AbsoluteMaxMultiplier"/>.</param>
    /// <returns>The breakdown; <see cref="FeeBreakdown.Zero"/> when the exit is not after the entry.</returns>
    public static FeeBreakdown Calculate(
        DateTime entryUtc,
        DateTime exitUtc,
        TariffSpec tariff,
        IReadOnlyList<PeakWindowSpec>? peakWindows,
        decimal occupancyMultiplier,
        decimal maxMultiplier)
    {
        ArgumentNullException.ThrowIfNull(tariff);
        var entry = ClampInstant(ToUtc(entryUtc));
        var exit = ClampInstant(ToUtc(exitUtc));
        if (exit <= entry)
        {
            return FeeBreakdown.Zero;
        }

        // long + clamp: an interval of thousands of years must not overflow int (SEC-SEG-07)
        var rawLong = (long)Math.Ceiling((exit - entry).TotalMinutes);
        var raw = (int)Math.Clamp(rawLong, 1L, MaxStayMinutes);
        if (rawLong > MaxStayMinutes)
        {
            exit = entry.AddMinutes(MaxStayMinutes);
        }

        if (tariff.GraceEnabled && raw <= tariff.GraceMinutes)
        {
            return new FeeBreakdown(raw, raw, true, [], 0, 0, [], [], 0, 0, 0, 0, 0, 0);
        }

        var t = Tariff.From(tariff);
        var billed = (int)Math.Min((raw + (long)t.Rounding - 1) / t.Rounding * t.Rounding, int.MaxValue);
        var evalLimit = Math.Min(billed, MaxBilledMinutes);
        var blocks = BuildBlocks(billed, t, evalLimit);
        var baseFee = blocks.Sum(b => b.Price);

        var cap = maxMultiplier < 1.0m ? AbsoluteMaxMultiplier : Math.Min(Round2(maxMultiplier), AbsoluteMaxMultiplier);
        var occupancy = occupancyMultiplier <= 0 ? 1.0m : Clamp(Round2(occupancyMultiplier), 1.0m, cap);
        var windows = PrepareWindows(peakWindows, cap);
        var minutes = EvaluateMinutes(entry, evalLimit, windows, ToHundredths(occupancy), ToHundredths(cap));

        var (best, basis) = FindWinningMark(blocks, minutes.Cumulative, t.Rounding, evalLimit);
        IReadOnlyList<FeeBlock> surchargeBlocks = [];
        IReadOnlyList<PeakLine> lines = [];
        long surcharge = 0;
        var peakMinutes = 0;
        if (best > 0)
        {
            surcharge = (best + 999) / 1000 * 1000;
            var prefix = Truncate(blocks, basis);
            surchargeBlocks = prefix
                .Select(b => ToFeeBlock(entry, b, BlockSurcharge(b, minutes.Cumulative, b.End)))
                .ToList();
            lines = BuildLines(entry, prefix, minutes, windows, occupancy, surcharge);
            peakMinutes = lines.Where(l => l.Kind == PeakLineKind.Peak).Sum(l => l.Minutes);
        }

        var overnightPeriods = CountOvernightPeriods(entry, exit, t.OvernightStart, t.OvernightEnd);
        var overnightFee = overnightPeriods * t.OvernightFee;

        return new FeeBreakdown(
            RawMinutes: raw,
            BilledMinutes: billed,
            GraceApplied: false,
            Blocks: blocks.Select(b => ToFeeBlock(entry, b, 0)).ToList(),
            BaseTimeFee: baseFee,
            SurchargeBasisMinutes: best > 0 ? basis : 0,
            SurchargeBlocks: surchargeBlocks,
            PeakLines: lines,
            PeakSurchargeBeforeRounding: best,
            PeakSurcharge: surcharge,
            PeakMinutes: peakMinutes,
            OvernightPeriods: overnightPeriods,
            OvernightFee: overnightFee,
            Total: baseFee + surcharge + overnightFee);
    }

    /// <summary>
    /// Counts the overnight windows (Vietnam time) the real stay intersects; same algorithm as Session's original
    /// SessionFeeCalculator.CountOvernightPeriods. Instants are clamped like <see cref="Calculate"/>.
    /// </summary>
    /// <param name="entryUtc">Entry, UTC.</param>
    /// <param name="exitUtc">Exit, UTC.</param>
    /// <param name="overnightStart">Local start of the overnight period.</param>
    /// <param name="overnightEnd">Local end of the overnight period.</param>
    /// <returns>The number of distinct overnight periods touched; 0 when the exit is not after the entry.</returns>
    public static int CountOvernightPeriods(DateTime entryUtc, DateTime exitUtc, TimeOnly overnightStart, TimeOnly overnightEnd)
    {
        var entry = ClampInstant(ToUtc(entryUtc));
        var exit = ClampInstant(ToUtc(exitUtc));
        if (exit <= entry)
        {
            return 0;
        }

        // The day loop is linear in the stay; the stay is capped so a garbage interval cannot loop for millennia
        if ((exit - entry).TotalMinutes > MaxStayMinutes)
        {
            exit = entry.AddMinutes(MaxStayMinutes);
        }

        var entryVn = entry + VietnamOffset;
        var exitVn = exit + VietnamOffset;

        var count = 0;
        var minDate = DateOnly.FromDateTime(entryVn).AddDays(-1);
        var maxDate = DateOnly.FromDateTime(exitVn);
        for (var date = minDate; date <= maxDate; date = date.AddDays(1))
        {
            var windowStart = date.ToDateTime(overnightStart, DateTimeKind.Utc);
            var windowEnd = overnightStart > overnightEnd
                ? date.AddDays(1).ToDateTime(overnightEnd, DateTimeKind.Utc)
                : date.ToDateTime(overnightEnd, DateTimeKind.Utc);

            var overlapStart = entryVn > windowStart ? entryVn : windowStart;
            var overlapEnd = exitVn < windowEnd ? exitVn : windowEnd;
            if (overlapEnd > overlapStart)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Formats raw minutes as "HHh MMm", e.g. 165 -> "02h 45m".
    /// </summary>
    /// <param name="rawMinutes">Minutes.</param>
    /// <returns>The duration text.</returns>
    public static string FormatDuration(int rawMinutes) => $"{rawMinutes / 60:D2}h {rawMinutes % 60:D2}m";

    /// <summary>
    /// Reads a time as UTC: Utc kept, Unspecified taken as UTC, Local converted.
    /// </summary>
    /// <param name="value">Time.</param>
    /// <returns>The same instant with Kind = Utc.</returns>
    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    /// <summary>
    /// Keeps an instant away from the ends of <see cref="DateTime"/> so offsets and rounding cannot overflow.
    /// </summary>
    /// <param name="utc">UTC instant.</param>
    /// <returns>The instant within [<see cref="MinInstant"/>, <see cref="MaxInstant"/>].</returns>
    private static DateTime ClampInstant(DateTime utc) =>
        utc < MinInstant ? MinInstant : utc > MaxInstant ? MaxInstant : utc;

    /// <summary>
    /// Rounds to 2 decimals, half away from zero.
    /// </summary>
    /// <param name="value">Value.</param>
    /// <returns>The rounded value.</returns>
    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Converts a 2-decimal multiplier to hundredths (1.25 -> 125); every multiplier is rounded to 2 decimals first,
    /// so whole-number arithmetic per minute is exact.
    /// </summary>
    /// <param name="multiplier">Multiplier with at most 2 decimals.</param>
    /// <returns>The multiplier in hundredths.</returns>
    private static int ToHundredths(decimal multiplier) => (int)(multiplier * 100m);

    /// <summary>
    /// Rounds an amount to whole VND, half up.
    /// </summary>
    /// <param name="value">Non-negative amount.</param>
    /// <returns>The rounded amount.</returns>
    private static long RoundVnd(decimal value) => (long)Math.Round(value, 0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Limits a value to a range.
    /// </summary>
    /// <param name="value">Value.</param>
    /// <param name="min">Lower bound.</param>
    /// <param name="max">Upper bound.</param>
    /// <returns>The value within [min, max].</returns>
    private static decimal Clamp(decimal value, decimal min, decimal max) => Math.Min(max, Math.Max(min, value));

    /// <summary>
    /// Builds the blocks of a stay of <paramref name="length"/> minutes: first block, hourly blocks cut at 24h, then
    /// extended blocks; the last block is cut at <paramref name="length"/>. Extended blocks are listed one by one only
    /// while they start before <paramref name="limit"/>; the rest of a longer stay is one tail block priced as the
    /// extended blocks it stands for, so the list stays short and the prices still add up to the base fee.
    /// </summary>
    /// <param name="length">Billed minutes.</param>
    /// <param name="t">Normalised tariff.</param>
    /// <param name="limit">Minutes evaluated for peak windows (at most <see cref="MaxBilledMinutes"/>).</param>
    /// <returns>The blocks in time order (minutes from entry).</returns>
    private static List<Block> BuildBlocks(int length, Tariff t, int limit)
    {
        // Same branch order as the original calculators: within the first block wins
        if (length <= t.FirstBlock)
        {
            return [new Block(FeeBlockKind.FirstBlock, 0, length, t.FirstBlockPrice)];
        }

        var blocks = new List<Block> { new(FeeBlockKind.FirstBlock, 0, t.FirstBlock, t.FirstBlockPrice) };
        var hourlyLimit = length <= DayMinutes ? length : DayMinutes;
        for (var start = t.FirstBlock; start < hourlyLimit; start += HourMinutes)
        {
            blocks.Add(new Block(FeeBlockKind.Hourly, start, Math.Min(start + HourMinutes, hourlyLimit), t.HourlyPrice));
        }

        var extendedStart = DayMinutes;
        for (; extendedStart < length && extendedStart < limit; extendedStart += t.ExtendedBlock)
        {
            blocks.Add(new Block(
                FeeBlockKind.Extended, extendedStart, Math.Min(extendedStart + t.ExtendedBlock, length), t.ExtendedBlockPrice));
        }

        if (extendedStart < length)
        {
            var tailBlocks = ((long)length - extendedStart + t.ExtendedBlock - 1) / t.ExtendedBlock;
            blocks.Add(new Block(FeeBlockKind.Extended, extendedStart, length, tailBlocks * t.ExtendedBlockPrice));
        }

        return blocks;
    }

    /// <summary>
    /// Blocks of a stay of <paramref name="length"/> minutes, taken from the blocks of a longer stay.
    /// </summary>
    /// <param name="blocks">Blocks of the full stay.</param>
    /// <param name="length">Prefix length.</param>
    /// <returns>Blocks starting before <paramref name="length"/>, the last one cut there.</returns>
    private static List<Block> Truncate(List<Block> blocks, int length) =>
        blocks.Where(b => b.Start < length).Select(b => b with { End = Math.Min(b.End, length) }).ToList();

    /// <summary>
    /// Keeps the usable windows with their capped multiplier and a fast form of their times and days.
    /// </summary>
    /// <param name="peakWindows">Windows as received.</param>
    /// <param name="cap">Effective cap.</param>
    /// <returns>Windows that can raise the price, in the received order.</returns>
    private static List<ActiveWindow> PrepareWindows(IReadOnlyList<PeakWindowSpec>? peakWindows, decimal cap)
    {
        var result = new List<ActiveWindow>();
        if (peakWindows is null)
        {
            return result;
        }

        for (var i = 0; i < peakWindows.Count; i++)
        {
            var w = peakWindows[i];
            if (w is null || w.IsEmpty)
            {
                continue;
            }

            var multiplier = Clamp(Round2(w.Multiplier), 1.0m, cap);
            if (multiplier <= 1.0m)
            {
                continue;
            }

            var mask = w.Days.Aggregate(0, (acc, d) => acc | (1 << (int)d));
            result.Add(new ActiveWindow(
                w, multiplier, ToHundredths(multiplier), w.Start.Ticks, w.End.Ticks, mask, w.CrossesMidnight));
        }

        return result;
    }

    /// <summary>
    /// Evaluates every minute up to <paramref name="limit"/>: the best window containing its start and the occurrence
    /// day of that window, plus the running sum of (multiplier − 1) in hundredths used by every prefix.
    /// </summary>
    /// <param name="entry">Entry, UTC.</param>
    /// <param name="limit">Minutes to evaluate (rounding minutes count too).</param>
    /// <param name="windows">Usable windows.</param>
    /// <param name="occupancy100">Nearly-full multiplier in hundredths.</param>
    /// <param name="cap100">Effective cap in hundredths.</param>
    /// <returns>Per-minute data.</returns>
    private static MinuteData EvaluateMinutes(DateTime entry, int limit, List<ActiveWindow> windows, int occupancy100, int cap100)
    {
        var data = new MinuteData(limit, windows, occupancy100, cap100);
        var localTicks = (entry + VietnamOffset).Ticks;
        for (var i = 0; i < limit; i++, localTicks += TicksPerMinute)
        {
            var dayNumber = (int)(localTicks / TimeSpan.TicksPerDay);
            var tod = localTicks % TimeSpan.TicksPerDay;
            // DateTime ticks 0 is a Monday
            var dow = (dayNumber + 1) % 7;
            var prevDow = (dow + 6) % 7;

            var bestIndex = -1;
            var bestMultiplier = 100;
            var bestDay = 0;
            for (var w = 0; w < windows.Count; w++)
            {
                var win = windows[w];
                int occurrenceDay;
                if (!win.CrossesMidnight)
                {
                    if (tod < win.StartTicks || tod >= win.EndTicks || (win.DayMask & (1 << dow)) == 0)
                    {
                        continue;
                    }

                    occurrenceDay = dayNumber;
                }
                else if (tod >= win.StartTicks && (win.DayMask & (1 << dow)) != 0)
                {
                    occurrenceDay = dayNumber;
                }
                else if (tod < win.EndTicks && (win.DayMask & (1 << prevDow)) != 0)
                {
                    // The early-morning part belongs to the window that started the day before
                    occurrenceDay = dayNumber - 1;
                }
                else
                {
                    continue;
                }

                // Ties keep the window listed first
                if (win.Multiplier100 > bestMultiplier)
                {
                    bestIndex = w;
                    bestMultiplier = win.Multiplier100;
                    bestDay = occurrenceDay;
                }
            }

            data.Window[i] = bestIndex;
            data.OccurrenceDay[i] = bestDay;
            data.Cumulative[i + 1] = data.Cumulative[i] + (data.MultiplierOf(i) - 100);
        }

        return data;
    }

    /// <summary>
    /// Finds the mark (multiple of the rounding step, up to <paramref name="limit"/>) with the largest raw surcharge in
    /// O(limit): blocks wholly before the mark keep their surcharge, only the block holding the mark is cut and
    /// recomputed. Ties go to the longest mark.
    /// </summary>
    /// <param name="blocks">Blocks of the full stay.</param>
    /// <param name="cumulative">Running sum of (multiplier − 1) in hundredths per minute.</param>
    /// <param name="rounding">Mark step (rounding minutes).</param>
    /// <param name="limit">Last minute evaluated (billed minutes, capped at <see cref="MaxBilledMinutes"/>).</param>
    /// <returns>The largest surcharge (0 when none) and its mark.</returns>
    private static (long Best, int Basis) FindWinningMark(List<Block> blocks, long[] cumulative, int rounding, int limit)
    {
        long best = 0;
        var basis = 0;
        long fullBefore = 0;
        var j = 0;
        for (var mark = rounding; mark <= limit; mark += rounding)
        {
            while (blocks[j].End < mark)
            {
                fullBefore += BlockSurcharge(blocks[j], cumulative, blocks[j].End);
                j++;
            }

            var value = fullBefore + BlockSurcharge(blocks[j], cumulative, mark);
            if (value > 0 && value >= best)
            {
                best = value;
                basis = mark;
            }
        }

        return (best, basis);
    }

    /// <summary>
    /// Surcharge of a block cut at <paramref name="end"/>: price × Σ(multiplier − 1) ÷ cut length, rounded to 1 VND.
    /// </summary>
    /// <param name="block">Block.</param>
    /// <param name="cumulative">Running sum of (multiplier − 1) in hundredths per minute.</param>
    /// <param name="end">Cut position (minutes from entry), after the block start and within the evaluated minutes.</param>
    /// <returns>The rounded surcharge.</returns>
    private static long BlockSurcharge(Block block, long[] cumulative, int end)
    {
        if (block.Price <= 0 || end <= block.Start)
        {
            return 0;
        }

        var excess = cumulative[end] - cumulative[block.Start];
        return excess <= 0 ? 0 : RoundVnd(block.Price * (decimal)excess / (100m * (end - block.Start)));
    }

    /// <summary>
    /// Builds the display lines of the winning prefix: each minute's window share (best multiplier − 1) goes to that
    /// window occurrence, the rest of the nearly-full multiplier to one Occupancy line; the rounding up to 1.000 is
    /// added to the largest line so the lines add up to the surcharge.
    /// </summary>
    /// <param name="entry">Entry, UTC.</param>
    /// <param name="prefix">Blocks of the winning prefix.</param>
    /// <param name="minutes">Per-minute data.</param>
    /// <param name="windows">Usable windows.</param>
    /// <param name="occupancy">Nearly-full multiplier.</param>
    /// <param name="surcharge">Rounded surcharge the lines must add up to.</param>
    /// <returns>Peak lines by start time, then the Occupancy line.</returns>
    private static List<PeakLine> BuildLines(
        DateTime entry, List<Block> prefix, MinuteData minutes, List<ActiveWindow> windows, decimal occupancy, long surcharge)
    {
        var acc = new Dictionary<(int Window, int Day), LineAccumulator>();
        var blockShares = new Dictionary<(int Window, int Day), long>();
        var occupancyKey = (-1, 0);
        foreach (var block in prefix)
        {
            blockShares.Clear();
            // Consecutive minutes of one window occurrence are summed locally and recorded once (long stays stay fast)
            var run = new Run();
            var occupancyRun = new Run();
            for (var i = block.Start; i < block.End; i++)
            {
                var window100 = minutes.WindowMultiplierOf(i);
                var windowShare = window100 - 100;
                var occupancyShare = minutes.MultiplierOf(i) - Math.Max(100, window100);
                if (windowShare > 0)
                {
                    var key = (minutes.Window[i], minutes.OccurrenceDay[i]);
                    if (run.Count > 0 && run.Key != key)
                    {
                        Flush(run);
                        run = new Run();
                    }

                    run.Add(key, i, windowShare);
                }

                if (occupancyShare > 0)
                {
                    occupancyRun.Add(occupancyKey, i, occupancyShare);
                }
            }

            Flush(run);
            Flush(occupancyRun);

            // Sum shares per block first so a line is price × exact sum ÷ length, as the block surcharge is
            foreach (var (key, share) in blockShares)
            {
                acc[key].Raw += block.Price * (decimal)share / (100m * (block.End - block.Start));
            }
        }

        var lines = acc
            .Where(kv => kv.Value.Raw > 0)
            .Select(kv =>
            {
                var (window, _) = kv.Key;
                var line = kv.Value;
                var start = entry.AddMinutes(line.First);
                var end = entry.AddMinutes(line.Last + 1);
                return window < 0
                    ? new PeakLine(PeakLineKind.Occupancy, start, end, null, null, line.Count, occupancy, RoundVnd(line.Raw))
                    : new PeakLine(
                        PeakLineKind.Peak, start, end, windows[window].Spec.Start, windows[window].Spec.End,
                        line.Count, windows[window].Multiplier, RoundVnd(line.Raw));
            })
            .OrderBy(l => l.Kind == PeakLineKind.Occupancy ? 1 : 0)
            .ThenBy(l => l.WindowStartUtc)
            .ToList();

        if (lines.Count > 0)
        {
            var diff = surcharge - lines.Sum(l => l.Amount);
            var largest = 0;
            for (var i = 1; i < lines.Count; i++)
            {
                if (lines[i].Amount > lines[largest].Amount)
                {
                    largest = i;
                }
            }

            lines[largest] = lines[largest] with { Amount = lines[largest].Amount + diff };
        }

        return lines;

        /// <summary>
        /// Records a run of minutes for a line (first/last minute and count) and its share for the current block.
        /// </summary>
        /// <param name="r">Run of minutes of one line inside the current block; ignored when empty.</param>
        void Flush(Run r)
        {
            if (r.Count == 0)
            {
                return;
            }

            if (!acc.TryGetValue(r.Key, out var line))
            {
                line = new LineAccumulator { First = r.First };
                acc[r.Key] = line;
            }

            line.Last = r.Last;
            line.Count += r.Count;
            blockShares[r.Key] = blockShares.GetValueOrDefault(r.Key) + r.Share;
        }
    }

    /// <summary>
    /// Converts an internal block to the public form.
    /// </summary>
    /// <param name="entry">Entry, UTC.</param>
    /// <param name="block">Block (minutes from entry).</param>
    /// <param name="surcharge">Rounded surcharge to report.</param>
    /// <returns>The public block.</returns>
    private static FeeBlock ToFeeBlock(DateTime entry, Block block, long surcharge) =>
        new(block.Kind, entry.AddMinutes(block.Start), entry.AddMinutes(block.End), block.End - block.Start, block.Price, surcharge);

    /// <summary>A block on the minute timeline: [Start, End) minutes from entry.</summary>
    /// <param name="Kind">Block kind.</param>
    /// <param name="Start">First minute.</param>
    /// <param name="End">Minute after the last one.</param>
    /// <param name="Price">Block price (for a tail block, the price of all the extended blocks it stands for).</param>
    private sealed record Block(FeeBlockKind Kind, int Start, int End, long Price);

    /// <summary>A window that can raise the price, with its times as ticks of the day and its days as a bit mask.</summary>
    /// <param name="Spec">The window.</param>
    /// <param name="Multiplier">Capped multiplier (&gt; 1.0).</param>
    /// <param name="Multiplier100">Capped multiplier in hundredths.</param>
    /// <param name="StartTicks">Start, ticks of the day.</param>
    /// <param name="EndTicks">End, ticks of the day.</param>
    /// <param name="DayMask">Bit per <see cref="DayOfWeek"/> the window starts on.</param>
    /// <param name="CrossesMidnight">Whether the end is before the start.</param>
    private sealed record ActiveWindow(
        PeakWindowSpec Spec, decimal Multiplier, int Multiplier100, long StartTicks, long EndTicks, int DayMask, bool CrossesMidnight);

    /// <summary>Minutes of one line inside one block, summed before they are recorded.</summary>
    private sealed class Run
    {
        /// <summary>Line key.</summary>
        public (int Window, int Day) Key { get; private set; }

        /// <summary>First minute of the run.</summary>
        public int First { get; private set; }

        /// <summary>Last minute of the run.</summary>
        public int Last { get; private set; }

        /// <summary>Minutes in the run.</summary>
        public int Count { get; private set; }

        /// <summary>Sum of the shares, in hundredths.</summary>
        public long Share { get; private set; }

        /// <summary>
        /// Adds one minute to the run.
        /// </summary>
        /// <param name="key">Line key (the same for every minute of a run).</param>
        /// <param name="minute">Minute index.</param>
        /// <param name="share">Share of the minute, in hundredths.</param>
        public void Add((int Window, int Day) key, int minute, long share)
        {
            if (Count == 0)
            {
                Key = key;
                First = minute;
            }

            Last = minute;
            Count++;
            Share += share;
        }
    }

    /// <summary>Accumulates one display line.</summary>
    private sealed class LineAccumulator
    {
        /// <summary>First attributed minute.</summary>
        public int First { get; init; }

        /// <summary>Last attributed minute.</summary>
        public int Last { get; set; }

        /// <summary>Attributed minutes.</summary>
        public int Count { get; set; }

        /// <summary>Unrounded amount.</summary>
        public decimal Raw { get; set; }
    }

    /// <summary>Per-minute evaluation of a stay, in whole hundredths (about 16 bytes per minute).</summary>
    private sealed class MinuteData
    {
        private readonly List<ActiveWindow> _windows;
        private readonly int _occupancy100;
        private readonly int _cap100;

        /// <summary>
        /// Allocates the arrays for the evaluated minutes.
        /// </summary>
        /// <param name="limit">Minutes evaluated.</param>
        /// <param name="windows">Usable windows.</param>
        /// <param name="occupancy100">Nearly-full multiplier in hundredths.</param>
        /// <param name="cap100">Cap in hundredths.</param>
        public MinuteData(int limit, List<ActiveWindow> windows, int occupancy100, int cap100)
        {
            _windows = windows;
            _occupancy100 = occupancy100;
            _cap100 = cap100;
            Window = new int[limit];
            OccurrenceDay = new int[limit];
            Cumulative = new long[limit + 1];
        }

        /// <summary>Index (in the usable windows) of the best window containing the minute; −1 for none.</summary>
        public int[] Window { get; }

        /// <summary>Vietnam day number the window occurrence started on.</summary>
        public int[] OccurrenceDay { get; }

        /// <summary>Cumulative[k] = Σ (multiplier − 1) in hundredths of minutes before k.</summary>
        public long[] Cumulative { get; }

        /// <summary>
        /// Multiplier of the best window containing a minute.
        /// </summary>
        /// <param name="minute">Minute index.</param>
        /// <returns>The window multiplier in hundredths; 100 when no window.</returns>
        public int WindowMultiplierOf(int minute) => Window[minute] >= 0 ? _windows[Window[minute]].Multiplier100 : 100;

        /// <summary>
        /// Effective multiplier of a minute: the larger of the window and the nearly-full multiplier, capped.
        /// </summary>
        /// <param name="minute">Minute index.</param>
        /// <returns>The multiplier in hundredths.</returns>
        public int MultiplierOf(int minute) => Math.Min(_cap100, Math.Max(WindowMultiplierOf(minute), _occupancy100));
    }

    /// <summary>Tariff with defaults applied to unusable values.</summary>
    /// <param name="Rounding">Rounding step.</param>
    /// <param name="FirstBlock">First block minutes.</param>
    /// <param name="ExtendedBlock">Extended block minutes.</param>
    /// <param name="FirstBlockPrice">First block price.</param>
    /// <param name="HourlyPrice">Hourly price.</param>
    /// <param name="ExtendedBlockPrice">Extended block price.</param>
    /// <param name="OvernightFee">Overnight fee.</param>
    /// <param name="OvernightStart">Overnight start.</param>
    /// <param name="OvernightEnd">Overnight end.</param>
    private sealed record Tariff(
        int Rounding, int FirstBlock, int ExtendedBlock, long FirstBlockPrice, long HourlyPrice, long ExtendedBlockPrice,
        long OvernightFee, TimeOnly OvernightStart, TimeOnly OvernightEnd)
    {
        /// <summary>
        /// Applies the defaults: minute settings must be positive (they divide) and within Parking's own limits
        /// (rounding 1 day, extended block 7 days; a first block longer than a day is kept, as before); prices may be 0 (free lot, Q7) but not negative.
        /// </summary>
        /// <param name="spec">Tariff as received.</param>
        /// <returns>The normalised tariff.</returns>
        public static Tariff From(TariffSpec spec) => new(
            spec.RoundingMinutes > 0 ? Math.Min(spec.RoundingMinutes, MaxRoundingMinutes) : 15,
            spec.FirstBlockMinutes > 0 ? spec.FirstBlockMinutes : 90,
            spec.ExtendedBlockMinutes > 0 ? Math.Min(spec.ExtendedBlockMinutes, MaxExtendedBlockMinutes) : 720,
            spec.FirstBlockPrice >= 0 ? spec.FirstBlockPrice : 30_000,
            spec.HourlyPrice >= 0 ? spec.HourlyPrice : 10_000,
            spec.ExtendedBlockPrice >= 0 ? spec.ExtendedBlockPrice : 75_000,
            spec.OvernightFee >= 0 ? spec.OvernightFee : 50_000,
            spec.OvernightStart,
            spec.OvernightEnd);
    }
}
