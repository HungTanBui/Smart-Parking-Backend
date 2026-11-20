using MediatR;
using SmartParking.Booking.Application.DTOs;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.RenewSubscription;

/// <summary>
/// Command to create a pending renewal order for an existing monthly subscription.
/// </summary>
/// <param name="SubscriptionId">Subscription identifier.</param>
/// <param name="UserId">Owner user identifier.</param>
/// <param name="Months">Additional months to extend (1..12).</param>
public sealed record RenewSubscriptionCommand(
    Guid SubscriptionId,
    Guid UserId,
    int Months) : IRequest<SubscriptionOrderDto>;
