using FluentValidation;
using MediatR;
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

    /// <summary>
    /// Initializes a new instance of <see cref="GetSubscriptionQuoteQueryHandler"/>.
    /// </summary>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    public GetSubscriptionQuoteQueryHandler(
        IParkingSlotGateway parkingSlotGateway,
        IMonthlySubscriptionRepository subscriptionRepository)
    {
        _parkingSlotGateway = parkingSlotGateway;
        _subscriptionRepository = subscriptionRepository;
    }

    /// <summary>
    /// Computes the total monthly fee and remaining random quota for a monthly subscription.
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

        var startUtc = DateTime.SpecifyKind(request.StartDate, DateTimeKind.Utc);
        var endUtc = startUtc.AddMonths(request.Months);

        var pricing = await _parkingSlotGateway.GetLotPricingAsync(request.ParkingLotId, cancellationToken);
        var totalAmount = pricing.MonthlyFee * request.Months;

        var allSlots = await _parkingSlotGateway.GetSlotsOfLotAsync(request.ParkingLotId, null, cancellationToken);
        var usableCount = allSlots.Count(s => s.IsActive &&
            !string.Equals(s.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(s.CurrentStatus, "Unavailable", StringComparison.OrdinalIgnoreCase));

        var busyFixed = await _subscriptionRepository.GetBusyFixedSlotIdsAsync(
            request.ParkingLotId, startUtc, endUtc, cancellationToken);
        var activeRandom = await _subscriptionRepository.CountOverlappingRandomSubscriptionsAsync(
            request.ParkingLotId, startUtc, endUtc, excludeSubscriptionId: null, cancellationToken);

        var remainingQuota = Math.Max(0, usableCount - busyFixed.Count - activeRandom);

        return new SubscriptionQuoteDto(
            request.ParkingLotId,
            "Random",
            startUtc,
            endUtc,
            request.Months,
            pricing.MonthlyFee,
            totalAmount,
            remainingQuota);
    }
}
