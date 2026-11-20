using MediatR;
using SmartParking.Booking.Application.DTOs;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.CancelSubscription;

/// <summary>
/// Cancels a pending monthly subscription (or a subscription that has not started yet).
/// </summary>
/// <param name="SubscriptionId">Subscription identifier.</param>
/// <param name="UserId">Owner user identifier.</param>
public sealed record CancelSubscriptionCommand(Guid SubscriptionId, Guid UserId) : IRequest<SubscriptionDto>;
