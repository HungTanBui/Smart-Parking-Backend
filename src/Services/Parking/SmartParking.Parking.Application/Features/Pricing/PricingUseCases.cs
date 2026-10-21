using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Enums;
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
public record GetEffectivePricingQuery(Guid LotId, DateTime AtUtc, bool CallerIsAdmin = false) : IRequest<PricingPolicyDto>;

public class GetEffectivePricingHandler : IRequestHandler<GetEffectivePricingQuery, PricingPolicyDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly ILotPricingRepository _pricing;

    public GetEffectivePricingHandler(IParkingLotRepository lots, ILotPricingRepository pricing)
    {
        _lots = lots;
        _pricing = pricing;
    }

    public async Task<PricingPolicyDto> Handle(GetEffectivePricingQuery request, CancellationToken cancellationToken)
    {
        await StructureRules.GetVisibleLotAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);

        var atUtc = request.AtUtc.Kind == DateTimeKind.Local ? request.AtUtc.ToUniversalTime() : request.AtUtc;
        var policy = await _pricing.GetEffectiveAsync(request.LotId, atUtc, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.NotFound.ToString(), "pricing", PricingMessages.PricingNotFound);

        var now = DateTime.UtcNow;
        var current = await _pricing.GetEffectiveAsync(request.LotId, now, cancellationToken);
        return PricingPolicyDto.From(policy, now, current?.Id, request.CallerIsAdmin);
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
/// a future time schedules the change; a past time is rejected.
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
    decimal? MaxDynamicMultiplier
) : IRequest<PricingPolicyDto>;

public class UpdatePricingCommandValidator : AbstractValidator<UpdatePricingCommand>
{
    public const long MaxPrice = 1_000_000_000;
    public const int MaxBlockMinutes = 1440;
    public const int MaxExtendedBlockMinutes = 10_080; // 7 days
    public const decimal MinMultiplier = 1.0m;
    public const decimal MaxMultiplier = 1.5m;

    /// <summary>Allowed clock difference between client and server for "now".</summary>
    public static readonly TimeSpan PastTolerance = TimeSpan.FromMinutes(1);

    public UpdatePricingCommandValidator()
    {
        Minutes(x => x.GraceMinutes, MaxBlockMinutes);
        Minutes(x => x.RoundingMinutes, MaxBlockMinutes);
        Minutes(x => x.ExtendedBlockMinutes, MaxExtendedBlockMinutes);

        RuleFor(x => x.FirstBlockMinutes)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(PricingMessages.FieldRequired)
            .GreaterThan(0).WithMessage(PricingMessages.MinutesInvalid.Replace("{MaxValue}", "1439"))
            .LessThan(MaxBlockMinutes).WithMessage(PricingMessages.FirstBlockTooLong);

        Price(x => x.FirstBlockPrice);
        Price(x => x.HourlyPrice);
        Price(x => x.ExtendedBlockPrice);
        Price(x => x.OvernightFee);
        Price(x => x.MonthlyFee);

        RuleFor(x => x.MaxDynamicMultiplier)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(PricingMessages.FieldRequired)
            .InclusiveBetween(MinMultiplier, MaxMultiplier).WithMessage(PricingMessages.MultiplierInvalid);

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

    private void Minutes(System.Linq.Expressions.Expression<Func<UpdatePricingCommand, int?>> field, int max) =>
        RuleFor(field)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(PricingMessages.FieldRequired)
            .InclusiveBetween(1, max).WithMessage(PricingMessages.MinutesInvalid.Replace("{MaxValue}", max.ToString()));

    private void Price(System.Linq.Expressions.Expression<Func<UpdatePricingCommand, long?>> field) =>
        RuleFor(field)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(PricingMessages.FieldRequired)
            .InclusiveBetween(0, MaxPrice).WithMessage(PricingMessages.PriceInvalid);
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

        ParkingLotFieldParser.TryParseTime(request.OvernightStart, out var overnightStart);
        ParkingLotFieldParser.TryParseTime(request.OvernightEnd, out var overnightEnd);

        var terms = new PricingTerms(
            request.GraceMinutes!.Value,
            request.RoundingMinutes!.Value,
            request.FirstBlockMinutes!.Value,
            request.FirstBlockPrice!.Value,
            request.HourlyPrice!.Value,
            request.ExtendedBlockMinutes!.Value,
            request.ExtendedBlockPrice!.Value,
            request.OvernightFee!.Value,
            overnightStart,
            overnightEnd,
            request.MonthlyFee!.Value,
            request.MaxDynamicMultiplier!.Value);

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
        return PricingPolicyDto.From(policy, now, current?.Id, includeAudit: true);
    }
}
