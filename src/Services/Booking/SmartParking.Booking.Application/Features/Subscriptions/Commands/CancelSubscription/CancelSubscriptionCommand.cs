using MediatR;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.DTOs;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.CancelSubscription;

/// <summary>
/// Cancels a pending monthly subscription or a not-yet-started active subscription.
/// The owner, the manager of the subscription's lot, and admins may cancel (staff may not); anyone
/// else receives 404 so subscription identifiers cannot be probed.
/// </summary>
/// <param name="SubscriptionId">Subscription identifier.</param>
/// <param name="Caller">The signed-in caller.</param>
public sealed record CancelSubscriptionCommand(Guid SubscriptionId, LotCaller Caller) : IRequest<SubscriptionDto>;
