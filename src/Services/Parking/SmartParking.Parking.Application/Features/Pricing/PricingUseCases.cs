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
/// </summary>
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
    decimal? OccupancyMultiplier = null
) : IRequest<PricingPolicyDto>;

public class UpdatePricingCommandValidator : AbstractValidator<UpdatePricingCommand>
{
    public const long MaxPrice = 1_000_000_000;
    public const int MaxBlockMinutes = 1440;
    public const int MaxExtendedBlockMinutes = 10_080; // 7 days
    public const decimal MinMultiplier = 1.0m;
    public const decimal MaxMultiplier = 1.5m;
    public const int MinOccupancyThreshold = 70;
    public const int MaxOccupancyThreshold = 95;

    /// <summary>Allowed clock difference between client and server for "now".</summary>
    public static readonly TimeSpan PastTolerance = TimeSpan.FromMinutes(1);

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

        RuleFor(x => x.EffectiveFrom)
            .Must(v => v == null || ToUtc(v.Value) >= DateTime.UtcNow - PastTolerance)
            .WithMessage(PricingMessages.EffectiveFromInPast);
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
    private readonly IParkingLotRepository _lots;
    private readonly ILotPricingRepository _pricing;
    private readonly IUnitOfWork _unitOfWork;

    public UpdatePricingHandler(IParkingLotRepository lots, ILotPricingRepository pricing, IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _pricing = pricing;
        _unitOfWork = unitOfWork;
    }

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

        var version = await _pricing.GetLatestVersionAsync(lot.Id, cancellationToken) + 1;
        var policy = LotPricingPolicy.Create(lot.Id, version, effectiveFrom, request.AdminId, terms);
        await _pricing.AddAsync(policy, cancellationToken);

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
}
