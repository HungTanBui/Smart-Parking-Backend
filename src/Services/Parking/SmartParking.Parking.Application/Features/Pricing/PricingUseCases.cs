using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Contracts.Errors;
using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Application.Features.Pricing.Common;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.Pricing;

// ── Effective tariff at time T (for Booking / Payment) ───────────────────

/// <summary>
/// Tariff in force for a lot at <paramref name="AtUtc"/>. Booking / Payment call this with the session start or
/// booking time to lock the price (BR-PAY-05). Throws 404 when the lot or its tariff does not exist.
/// </summary>
public record GetEffectivePricingQuery(Guid LotId, DateTime AtUtc, bool CallerIsAdmin = false) : IRequest<EffectivePricingDto>;

public class GetEffectivePricingHandler : IRequestHandler<GetEffectivePricingQuery, EffectivePricingDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly ILotPricingRepository _pricing;

    public GetEffectivePricingHandler(IParkingLotRepository lots, ILotPricingRepository pricing)
    {
        _lots = lots;
        _pricing = pricing;
    }

    public async Task<EffectivePricingDto> Handle(GetEffectivePricingQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);

        var atUtc = request.AtUtc.Kind == DateTimeKind.Local ? request.AtUtc.ToUniversalTime() : request.AtUtc;
        var policy = await _pricing.GetEffectiveAsync(request.LotId, atUtc, cancellationToken)
            ?? throw new NotFoundException(CommonErrorCodes.NotFound, "pricing", PricingMessages.PricingNotFound);

        var now = DateTime.UtcNow;
        var current = await _pricing.GetEffectiveAsync(request.LotId, now, cancellationToken);
        return EffectivePricingDto.From(PricingPolicyDto.From(policy, now, current?.Id, request.CallerIsAdmin));
    }
}

// ── History (Admin) ──────────────────────────────────────────────────────

/// <summary>All versions, newest version first (scheduled future versions included).</summary>
/// <param name="LotId">Lot to read.</param>
public record GetPricingHistoryQuery(Guid LotId) : IRequest<IReadOnlyList<PricingPolicyDto>>;

public class GetPricingHistoryHandler : IRequestHandler<GetPricingHistoryQuery, IReadOnlyList<PricingPolicyDto>>
{
    private readonly IParkingLotRepository _lots;
    private readonly ILotPricingRepository _pricing;

    public GetPricingHistoryHandler(IParkingLotRepository lots, ILotPricingRepository pricing)
    {
        _lots = lots;
        _pricing = pricing;
    }

    /// <summary>
    /// Lists every tariff version of the lot, newest first, marking the current and the scheduled ones.
    /// </summary>
    /// <param name="request">Lot to read.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>All versions with their weekly peak schedule and audit fields.</returns>
    public async Task<IReadOnlyList<PricingPolicyDto>> Handle(GetPricingHistoryQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, callerIsAdmin: true, cancellationToken);

        var versions = await _pricing.GetByLotAsync(request.LotId, cancellationToken);
        var now = DateTime.UtcNow;
        var current = PricingResolver.EffectiveAt(versions, now);
        return versions.Select(v => PricingPolicyDto.From(v, now, current?.Id, includeAudit: true)).ToList();
    }
}

// ── New version (Admin) ──────────────────────────────────────────────────

/// <summary>
/// Creates a new tariff version (the previous ones are kept). <paramref name="EffectiveFrom"/> empty = now;
/// a future time schedules the change; a past time is rejected. Dynamic pricing fields not sent keep the current
/// values; <paramref name="SecondPeakStart"/> and <paramref name="SecondPeakEnd"/> sent empty remove the second window.
/// <paramref name="PeakWindows"/> sent replaces the whole weekly schedule (empty = no peak hours) and wins over the
/// legacy peak fields; not sent keeps the current schedule unless legacy peak fields are sent (older clients).
/// </summary>
/// <param name="LotId">Lot whose tariff changes.</param>
/// <param name="AdminId">Admin or manager saving the version.</param>
/// <param name="EffectiveFrom">UTC time the version takes effect; null = now.</param>
/// <param name="GraceMinutes">Free minutes after entry before any fee.</param>
/// <param name="RoundingMinutes">Billing rounds the stay up to this many minutes.</param>
/// <param name="FirstBlockMinutes">Length of the first billing block, in minutes.</param>
/// <param name="FirstBlockPrice">Price of the first block, whole VND.</param>
/// <param name="HourlyPrice">Price of each hour after the first block, whole VND.</param>
/// <param name="ExtendedBlockMinutes">Block length for stays beyond 24 hours, in minutes.</param>
/// <param name="ExtendedBlockPrice">Price of each extended block, whole VND.</param>
/// <param name="OvernightFee">Flat overnight fee, whole VND.</param>
/// <param name="OvernightStart">Local start of the overnight period, "HH:mm".</param>
/// <param name="OvernightEnd">Local end of the overnight period, "HH:mm".</param>
/// <param name="MonthlyFee">Monthly pass price, whole VND.</param>
/// <param name="MaxDynamicMultiplier">Upper bound of any dynamic multiplier.</param>
/// <param name="PeakStart">Legacy first peak start, "HH:mm" (older clients).</param>
/// <param name="PeakEnd">Legacy first peak end, "HH:mm" (older clients).</param>
/// <param name="OccupancyThresholdPercent">Occupancy percentage above which the lot counts as nearly full.</param>
/// <param name="SecondPeakStart">Legacy second peak start; empty removes the window.</param>
/// <param name="SecondPeakEnd">Legacy second peak end; empty removes the window.</param>
/// <param name="PeakWeekdaysOnly">Whether the legacy peak windows apply Monday to Friday only.</param>
/// <param name="PeakMultiplier">Shared peak multiplier, used by windows without their own one.</param>
/// <param name="OccupancyMultiplier">Multiplier applied while the lot is nearly full.</param>
/// <param name="PeakWindows">Whole weekly schedule; null keeps the current one.</param>
public record UpdatePricingCommand(
    Guid LotId,
    Guid AdminId,
    DateTime? EffectiveFrom,
    int? GraceMinutes,
    int? RoundingMinutes,
    int? FirstBlockMinutes,
    long? FirstBlockPrice,
    long? HourlyPrice,
    int? ExtendedBlockMinutes,
    long? ExtendedBlockPrice,
    long? OvernightFee,
    string? OvernightStart,
    string? OvernightEnd,
    long? MonthlyFee,
    decimal? MaxDynamicMultiplier,
    string? PeakStart = null,
    string? PeakEnd = null,
    int? OccupancyThresholdPercent = null,
    string? SecondPeakStart = null,
    string? SecondPeakEnd = null,
    bool? PeakWeekdaysOnly = null,
    decimal? PeakMultiplier = null,
    decimal? OccupancyMultiplier = null,
    IReadOnlyList<PeakWindowInput>? PeakWindows = null
) : IRequest<PricingPolicyDto>;

/// <summary>One peak window as sent by the client.</summary>
/// <param name="Start">Local start "HH:mm".</param>
/// <param name="End">Local end "HH:mm" (before the start = crosses midnight).</param>
/// <param name="Days">ISO days the window starts on: 1 = Monday … 7 = Sunday.</param>
/// <param name="Multiplier">Window multiplier; empty uses the shared peak multiplier.</param>
public record PeakWindowInput(string? Start, string? End, IReadOnlyList<int>? Days, decimal? Multiplier);

public class UpdatePricingCommandValidator : AbstractValidator<UpdatePricingCommand>
{
    public const long MaxPrice = 1_000_000_000;
    public const int MaxBlockMinutes = 1440;
    public const int MaxExtendedBlockMinutes = 10_080; // 7 days
    public const decimal MinMultiplier = 1.0m;
    // Keep equal to SmartParking.Shared.Pricing.SegmentedFeeCalculator.AbsoluteMaxMultiplier: Booking and Session cap
    // every multiplier at that value, so a higher cap here would be cut silently (SEC-PEAK-07). Change both together.
    public const decimal MaxMultiplier = 1.5m;
    public const int MinOccupancyThreshold = 70;
    public const int MaxOccupancyThreshold = 95;

    /// <summary>Allowed clock difference between client and server for "now".</summary>
    public static readonly TimeSpan PastTolerance = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Builds the rules of a new tariff version: prices, times, multipliers, the weekly peak schedule (at most 10
    /// windows, valid days, no overlap) and an effective time that is not in the past.
    /// </summary>
    public UpdatePricingCommandValidator()
    {
        OptionalMinutes(x => x.GraceMinutes, MaxBlockMinutes);
        OptionalMinutes(x => x.RoundingMinutes, MaxBlockMinutes);
        OptionalMinutes(x => x.ExtendedBlockMinutes, MaxExtendedBlockMinutes);

        RuleFor(x => x.FirstBlockMinutes)
            .Cascade(CascadeMode.Stop)
            .GreaterThan(0).WithMessage(PricingMessages.MinutesInvalid.Replace("{MaxValue}", "1439"))
            .LessThan(MaxBlockMinutes).WithMessage(PricingMessages.FirstBlockTooLong)
            .When(x => x.FirstBlockMinutes.HasValue);

        RuleFor(x => x.HourlyPrice)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(PricingMessages.FieldRequired)
            .InclusiveBetween(0, MaxPrice).WithMessage(PricingMessages.PriceInvalid);

        OptionalPrice(x => x.FirstBlockPrice);
        OptionalPrice(x => x.ExtendedBlockPrice);
        OptionalPrice(x => x.OvernightFee);
        OptionalPrice(x => x.MonthlyFee);

        RuleFor(x => x.MaxDynamicMultiplier)
            .InclusiveBetween(MinMultiplier, MaxMultiplier)
            .When(x => x.MaxDynamicMultiplier.HasValue)
            .WithMessage(PricingMessages.MultiplierInvalid);

        // Bounded so a manager cannot turn the surcharge into a permanent price rise (too low) or switch it off silently (100)
        RuleFor(x => x.OccupancyThresholdPercent)
            .InclusiveBetween(MinOccupancyThreshold, MaxOccupancyThreshold)
            .When(x => x.OccupancyThresholdPercent.HasValue)
            .WithMessage(PricingMessages.OccupancyThresholdInvalid);

        RuleFor(x => x.PeakMultiplier)
            .InclusiveBetween(MinMultiplier, MaxMultiplier)
            .When(x => x.PeakMultiplier.HasValue)
            .WithMessage(PricingMessages.TriggerMultiplierInvalid);

        RuleFor(x => x.OccupancyMultiplier)
            .InclusiveBetween(MinMultiplier, MaxMultiplier)
            .When(x => x.OccupancyMultiplier.HasValue)
            .WithMessage(PricingMessages.TriggerMultiplierInvalid);

        // Second peak window: both times, or both empty to remove it
        When(x => x.SecondPeakStart != null || x.SecondPeakEnd != null, () =>
        {
            RuleFor(x => x)
                .Must(x => string.IsNullOrWhiteSpace(x.SecondPeakStart) == string.IsNullOrWhiteSpace(x.SecondPeakEnd))
                .WithMessage(PricingMessages.SecondPeakIncomplete)
                .OverridePropertyName("secondPeakEnd");

            RuleFor(x => x.SecondPeakStart)
                .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(PricingMessages.TimeInvalid)
                .When(x => !string.IsNullOrWhiteSpace(x.SecondPeakStart));

            RuleFor(x => x.SecondPeakEnd)
                .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(PricingMessages.TimeInvalid)
                .When(x => !string.IsNullOrWhiteSpace(x.SecondPeakEnd));

            RuleFor(x => x)
                .Must(x => !(ParkingLotFieldParser.TryParseTime(x.SecondPeakStart, out var s) &&
                             ParkingLotFieldParser.TryParseTime(x.SecondPeakEnd, out var e) && s == e))
                .WithMessage(PricingMessages.PeakSameTime)
                .OverridePropertyName("secondPeakEnd");
        });

        When(x => x.OvernightStart != null || x.OvernightEnd != null, () =>
        {
            RuleFor(x => x.OvernightStart)
                .Cascade(CascadeMode.Stop)
                .NotEmpty().WithMessage(PricingMessages.FieldRequired)
                .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(PricingMessages.TimeInvalid);

            RuleFor(x => x.OvernightEnd)
                .Cascade(CascadeMode.Stop)
                .NotEmpty().WithMessage(PricingMessages.FieldRequired)
                .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(PricingMessages.TimeInvalid);

            RuleFor(x => x)
                .Must(x => !(ParkingLotFieldParser.TryParseTime(x.OvernightStart, out var s) &&
                             ParkingLotFieldParser.TryParseTime(x.OvernightEnd, out var e) && s == e))
                .WithMessage(PricingMessages.OvernightSameTime)
                .OverridePropertyName("overnightEnd");
        });

        When(x => x.PeakStart != null || x.PeakEnd != null, () =>
        {
            RuleFor(x => x.PeakStart)
                .Cascade(CascadeMode.Stop)
                .NotEmpty().WithMessage(PricingMessages.FieldRequired)
                .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(PricingMessages.TimeInvalid);

            RuleFor(x => x.PeakEnd)
                .Cascade(CascadeMode.Stop)
                .NotEmpty().WithMessage(PricingMessages.FieldRequired)
                .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(PricingMessages.TimeInvalid);

            RuleFor(x => x)
                .Must(x => !(ParkingLotFieldParser.TryParseTime(x.PeakStart, out var s) &&
                             ParkingLotFieldParser.TryParseTime(x.PeakEnd, out var e) && s == e))
                .WithMessage(PricingMessages.PeakSameTime)
                .OverridePropertyName("peakEnd");
        });

        When(x => x.PeakWindows != null, () =>
        {
            RuleFor(x => x.PeakWindows!.Count)
                .LessThanOrEqualTo(PeakWindow.MaxWindows).WithMessage(PricingMessages.PeakWindowsTooMany)
                .OverridePropertyName("peakWindows");

            // Child keys are camelCase ("peakWindows[0].start") like the JSON, so clients can map them to their fields
            RuleForEach(x => x.PeakWindows).ChildRules(window =>
            {
                window.RuleFor(w => w.Start)
                    .Cascade(CascadeMode.Stop)
                    .NotEmpty().WithMessage(PricingMessages.FieldRequired)
                    .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(PricingMessages.TimeInvalid)
                    .OverridePropertyName("start");

                window.RuleFor(w => w.End)
                    .Cascade(CascadeMode.Stop)
                    .NotEmpty().WithMessage(PricingMessages.FieldRequired)
                    .Must(v => ParkingLotFieldParser.TryParseTime(v, out _)).WithMessage(PricingMessages.TimeInvalid)
                    .OverridePropertyName("end");

                window.RuleFor(w => w)
                    .Must(w => !(ParkingLotFieldParser.TryParseTime(w.Start, out var s) &&
                                 ParkingLotFieldParser.TryParseTime(w.End, out var e) && s == e))
                    .WithMessage(PricingMessages.PeakSameTime)
                    .OverridePropertyName("end");

                window.RuleFor(w => w.Days)
                    .Cascade(CascadeMode.Stop)
                    .Must(d => d is { Count: > 0 }).WithMessage(PricingMessages.PeakWindowDaysRequired)
                    .Must(d => d!.All(v => v is >= 1 and <= 7) && d!.Distinct().Count() == d!.Count)
                    .WithMessage(PricingMessages.PeakWindowDaysInvalid)
                    .OverridePropertyName("days");

                // Same precision as the shared multiplier columns (decimal(3,2)), so what is shown is what is charged
                window.RuleFor(w => w.Multiplier)
                    .Cascade(CascadeMode.Stop)
                    .InclusiveBetween(MinMultiplier, MaxMultiplier).WithMessage(PricingMessages.PeakWindowMultiplierInvalid)
                    .PrecisionScale(3, 2, true).WithMessage(PricingMessages.PeakWindowMultiplierDecimals)
                    .When(w => w.Multiplier.HasValue)
                    .OverridePropertyName("multiplier");
            });

            // Overlapping windows are refused so each minute of the week has at most one peak multiplier
            RuleFor(x => x.PeakWindows).Custom((windows, context) =>
            {
                var parsed = ParsePeakWindows(windows!);
                if (parsed == null || PeakWindow.FindOverlap(parsed) is not { } overlap)
                {
                    return;
                }

                context.AddFailure("peakWindows", string.Format(
                    PricingMessages.PeakWindowsOverlap,
                    overlap.First + 1,
                    overlap.Second + 1,
                    DayNames[overlap.IsoDay - 1],
                    overlap.From.ToString("HH:mm"),
                    overlap.To.ToString("HH:mm")));
            });
        });

        RuleFor(x => x.EffectiveFrom)
            .Must(v => v == null || ToUtc(v.Value) >= DateTime.UtcNow - PastTolerance)
            .WithMessage(PricingMessages.EffectiveFromInPast);
    }

    private static readonly string[] DayNames = ["thứ 2", "thứ 3", "thứ 4", "thứ 5", "thứ 6", "thứ 7", "chủ nhật"];

    /// <summary>
    /// Domain windows of a request, or null while any window is still invalid (its own rules report it).
    /// </summary>
    /// <param name="windows">Windows as sent.</param>
    /// <returns>The parsed windows, or null.</returns>
    public static IReadOnlyList<PeakWindow>? ParsePeakWindows(IReadOnlyList<PeakWindowInput> windows)
    {
        var parsed = new List<PeakWindow>(windows.Count);
        foreach (var w in windows)
        {
            if (!ParkingLotFieldParser.TryParseTime(w.Start, out var start) || !ParkingLotFieldParser.TryParseTime(w.End, out var end)
                || start == end || w.Days is not { Count: > 0 } days || days.Any(d => d is < 1 or > 7))
            {
                return null;
            }

            parsed.Add(new PeakWindow(start, end, PeakWindow.FromIsoDays(days), w.Multiplier));
        }

        return parsed;
    }

    public static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc) // no offset given: treated as UTC
    };

    private void OptionalMinutes(System.Linq.Expressions.Expression<Func<UpdatePricingCommand, int?>> field, int max) =>
        RuleFor(field)
            .InclusiveBetween(1, max)
            .When(x => field.Compile()(x).HasValue)
            .WithMessage(PricingMessages.MinutesInvalid.Replace("{MaxValue}", max.ToString()));

    private void OptionalPrice(System.Linq.Expressions.Expression<Func<UpdatePricingCommand, long?>> field) =>
        RuleFor(field)
            .InclusiveBetween(0, MaxPrice)
            .When(x => field.Compile()(x).HasValue)
            .WithMessage(PricingMessages.PriceInvalid);
}

public class UpdatePricingHandler : IRequestHandler<UpdatePricingCommand, PricingPolicyDto>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IParkingLotRepository _lots;
    private readonly ILotPricingRepository _pricing;
    private readonly IUnitOfWork _unitOfWork;

    public UpdatePricingHandler(IParkingLotRepository lots, ILotPricingRepository pricing, IUnitOfWork unitOfWork, IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _lots = lots;
        _pricing = pricing;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Creates a new tariff version from the request, keeping current values for fields not sent. Refuses a tariff
    /// identical to the one in force at the new effective time.
    /// </summary>
    /// <param name="request">Lot, author, effective time and new values.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created version.</returns>
    public async Task<PricingPolicyDto> Handle(UpdatePricingCommand request, CancellationToken cancellationToken)
    {
        var lot = await StructureRules.GetLotForUpdateAsync(_lots, request.LotId, cancellationToken);

        var now = DateTime.UtcNow;
        var requested = request.EffectiveFrom.HasValue ? UpdatePricingCommandValidator.ToUtc(request.EffectiveFrom.Value) : now;
        var effectiveFrom = requested < now ? now : requested; // within the clock tolerance = now

        var currentPolicy = await _pricing.GetEffectiveAsync(lot.Id, now, cancellationToken);
        var fallback = currentPolicy?.Terms ?? PricingTerms.Default;

        var overnightStart = ParkingLotFieldParser.TryParseTime(request.OvernightStart, out var parsedStart)
            ? parsedStart
            : fallback.OvernightStart;
        var overnightEnd = ParkingLotFieldParser.TryParseTime(request.OvernightEnd, out var parsedEnd)
            ? parsedEnd
            : fallback.OvernightEnd;
        var peakStart = ParkingLotFieldParser.TryParseTime(request.PeakStart, out var parsedPeakStart)
            ? parsedPeakStart
            : fallback.PeakStart;
        var peakEnd = ParkingLotFieldParser.TryParseTime(request.PeakEnd, out var parsedPeakEnd)
            ? parsedPeakEnd
            : fallback.PeakEnd;

        var (secondPeakStart, secondPeakEnd) = (request.SecondPeakStart, request.SecondPeakEnd) switch
        {
            (null, null) => (fallback.SecondPeakStart, fallback.SecondPeakEnd),
            var (s, e) when ParkingLotFieldParser.TryParseTime(s, out var start) && ParkingLotFieldParser.TryParseTime(e, out var end)
                => ((TimeOnly?)start, (TimeOnly?)end),
            _ => ((TimeOnly?)null, (TimeOnly?)null) // both empty (the validator rejects anything else)
        };

        var terms = new PricingTerms(
            GraceMinutes: request.GraceMinutes ?? fallback.GraceMinutes,
            RoundingMinutes: request.RoundingMinutes ?? fallback.RoundingMinutes,
            FirstBlockMinutes: request.FirstBlockMinutes ?? fallback.FirstBlockMinutes,
            FirstBlockPrice: request.FirstBlockPrice ?? fallback.FirstBlockPrice,
            HourlyPrice: request.HourlyPrice!.Value,
            ExtendedBlockMinutes: request.ExtendedBlockMinutes ?? fallback.ExtendedBlockMinutes,
            ExtendedBlockPrice: request.ExtendedBlockPrice ?? fallback.ExtendedBlockPrice,
            OvernightFee: request.OvernightFee ?? fallback.OvernightFee,
            OvernightStart: overnightStart,
            OvernightEnd: overnightEnd,
            MonthlyFee: request.MonthlyFee ?? fallback.MonthlyFee,
            MaxDynamicMultiplier: request.MaxDynamicMultiplier ?? fallback.MaxDynamicMultiplier,
            PeakStart: peakStart,
            PeakEnd: peakEnd,
            OccupancyThresholdPercent: request.OccupancyThresholdPercent ?? fallback.OccupancyThresholdPercent,
            SecondPeakStart: secondPeakStart,
            SecondPeakEnd: secondPeakEnd,
            PeakWeekdaysOnly: request.PeakWeekdaysOnly ?? fallback.PeakWeekdaysOnly,
            PeakMultiplier: request.PeakMultiplier ?? fallback.PeakMultiplier,
            OccupancyMultiplier: request.OccupancyMultiplier ?? fallback.OccupancyMultiplier);
        terms = terms with { PeakWindows = ResolvePeakWindows(request, fallback, terms) };

        // Saving the tariff already in force at that time would only add a confusing duplicate version
        var inForceThen = await _pricing.GetEffectiveAsync(lot.Id, effectiveFrom, cancellationToken);
        if (inForceThen != null && terms.HasSameTariffAs(inForceThen.Terms))
        {
            throw new SmartParking.Parking.Application.Common.Exceptions.BusinessRuleException(PricingMessages.PricingUnchanged, PricingErrorCodes.PricingUnchanged);
        }

        var version = await _pricing.GetLatestVersionAsync(lot.Id, cancellationToken) + 1;
        var policy = LotPricingPolicy.Create(lot.Id, version, effectiveFrom, request.AdminId, terms);
        await _pricing.AddAsync(policy, cancellationToken);

        _auditTrail?.Record(new AuditEntry(AuditModules.Parking, AuditActions.PricingUpdate, "LotPricingPolicy", policy.Id.ToString())
        {
            LotId = lot.Id,
            Before = new { version = inForceThen?.Version },
            After = new { version, effectiveFrom }
        });
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // Another admin saved the same version number at the same time
            throw new ConflictException(PricingMessages.VersionConflict);
        }

        var current = await _pricing.GetEffectiveAsync(lot.Id, now, cancellationToken);
        // The caller has just created this version; its creation time adds nothing
        return PricingPolicyDto.From(policy, now, current?.Id, includeAudit: true) with { CreatedAt = null };
    }

    /// <summary>
    /// Weekly schedule of the new version: the one sent; otherwise the current one, unless an older client changed
    /// the legacy peak fields of a schedule they fully describe (then those fields are the schedule again). An older
    /// client changing them on a schedule they cannot describe is refused, so windows it never showed are not lost.
    /// </summary>
    /// <param name="request">The update request.</param>
    /// <param name="fallback">Tariff currently in force.</param>
    /// <param name="sent">New terms built from the request, legacy peak fields included.</param>
    /// <returns>The schedule to store; null means the legacy two-window fields apply.</returns>
    /// <exception cref="SmartParking.Parking.Application.Common.Exceptions.BusinessRuleException">
    /// An older client changed the peak hours of a weekly schedule.
    /// </exception>
    private static IReadOnlyList<PeakWindow>? ResolvePeakWindows(UpdatePricingCommand request, PricingTerms fallback, PricingTerms sent)
    {
        if (request.PeakWindows != null)
        {
            // The validator already rejected anything that does not parse
            return UpdatePricingCommandValidator.ParsePeakWindows(request.PeakWindows) ?? [];
        }

        var legacyPeakSent = request.PeakStart != null || request.PeakEnd != null || request.SecondPeakStart != null
            || request.SecondPeakEnd != null || request.PeakWeekdaysOnly.HasValue;
        if (!legacyPeakSent || fallback.PeakWindows is null || sent.HasSameLegacyPeakAs(fallback))
        {
            // Older clients always send the legacy fields back; unchanged ones must not wipe the schedule
            return fallback.PeakWindows;
        }

        if (fallback.LegacyFieldsDescribeSchedule())
        {
            return null;
        }

        throw new SmartParking.Parking.Application.Common.Exceptions.BusinessRuleException(
            PricingMessages.PeakScheduleClientOutdated, PricingErrorCodes.PeakScheduleClientOutdated);
    }
}
