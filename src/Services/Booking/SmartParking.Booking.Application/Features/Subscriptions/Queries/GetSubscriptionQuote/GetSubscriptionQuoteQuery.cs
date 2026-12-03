using FluentValidation;
using MediatR;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionQuote;

/// <summary>
/// Query to preview pricing and random-plan quota for a monthly subscription before registering.
/// </summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="PlanType">Slot allocation mode (defaults to and only supports "Random").</param>
/// <param name="StartDate">Proposed start date (UTC).</param>
/// <param name="Months">Duration in months (1..12).</param>
public sealed record GetSubscriptionQuoteQuery(
    Guid ParkingLotId,
    string? PlanType = "Random",
    DateTime StartDate = default,
    int Months = 1) : IRequest<SubscriptionQuoteDto>;

/// <summary>
/// Validates <see cref="GetSubscriptionQuoteQuery"/>.
/// </summary>
public class GetSubscriptionQuoteQueryValidator : AbstractValidator<GetSubscriptionQuoteQuery>
{
    /// <summary>
    /// Initializes validation rules for subscription quote queries.
    /// </summary>
    public GetSubscriptionQuoteQueryValidator()
    {
        RuleFor(x => x.ParkingLotId).NotEmpty();
        RuleFor(x => x.PlanType)
            .Must(p => string.IsNullOrWhiteSpace(p) || string.Equals(p, "Random", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Hiện tại vé tháng chỉ hỗ trợ gói chỗ ngẫu nhiên (Random).");
        RuleFor(x => x.Months).InclusiveBetween(1, 12);
    }
}

/// <summary>
/// Handles calculating a monthly subscription quote.
/// </summary>
public class GetSubscriptionQuoteQueryHandler : IRequestHandler<GetSubscriptionQuoteQuery, SubscriptionQuoteDto>
{
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly BookingOptions _options;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="GetSubscriptionQuoteQueryHandler"/>.
    /// </summary>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="options">Optional booking feature options.</param>
    /// <param name="timeProvider">Optional clock provider.</param>
    public GetSubscriptionQuoteQueryHandler(
        IParkingSlotGateway parkingSlotGateway,
        IMonthlySubscriptionRepository subscriptionRepository,
        BookingOptions? options = null,
        TimeProvider? timeProvider = null)
    {
        _parkingSlotGateway = parkingSlotGateway;
        _subscriptionRepository = subscriptionRepository;
        _options = options ?? new BookingOptions();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Computes the total monthly fee and remaining random quota (&lt; 30% of usable lot capacity) for a monthly subscription.
    /// </summary>
    /// <param name="request">The quote query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The calculated <see cref="SubscriptionQuoteDto"/>.</returns>
    public async Task<SubscriptionQuoteDto> Handle(GetSubscriptionQuoteQuery request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.PlanType) &&
            !string.Equals(request.PlanType, "Random", StringComparison.OrdinalIgnoreCase))
        {
            throw new Common.Exceptions.BusinessRuleException(
                Common.Constants.ErrorCodes.MSG_SUBSCRIPTION_FIXED_PLAN_DISABLED,
                Common.Constants.ErrorCodes.CODE_SUBSCRIPTION_FIXED_PLAN_DISABLED);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var startUtc = DateTime.SpecifyKind(request.StartDate == default ? now : request.StartDate, DateTimeKind.Utc);
        var endUtc = startUtc.AddMonths(request.Months);

        var pricing = await _parkingSlotGateway.GetLotPricingAsync(request.ParkingLotId, cancellationToken);
        var totalAmount = pricing.MonthlyFee * request.Months;

        var allSlots = await _parkingSlotGateway.GetSlotsOfLotAsync(request.ParkingLotId, null, cancellationToken);
        var usableCount = allSlots.Count(s => s.IsActive &&
            !string.Equals(s.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(s.CurrentStatus, "Unavailable", StringComparison.OrdinalIgnoreCase));

        var maxQuota = SubscriptionCapacityPolicy.CalculateMaxAllowedSubscriptions(
            usableCount, _options.MaxLotCapacityPercent);
        var occupiedCount = usableCount > 0
            ? await _subscriptionRepository.CountOverlappingLiveSubscriptionsAsync(
                request.ParkingLotId, startUtc, endUtc, now, excludeSubscriptionId: null, cancellationToken)
            : 0;
        var remainingQuota = SubscriptionCapacityPolicy.CalculateRemainingQuota(
            occupiedCount, usableCount, _options.MaxLotCapacityPercent);

        return new SubscriptionQuoteDto(
            request.ParkingLotId,
            "Random",
            startUtc,
            endUtc,
            request.Months,
            pricing.MonthlyFee,
            totalAmount,
            remainingQuota,
            maxQuota,
            usableCount);
    }
}
