using MediatR;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.ExpirePendingSubscriptions;

/// <summary>
/// Expires overdue pending subscription orders and ended active subscriptions.
/// </summary>
/// <param name="UserId">Optional user ID filter when expiring a user's lapsed pending orders inline.</param>
public sealed record ExpirePendingSubscriptionsCommand(Guid? UserId = null) : IRequest<int>;
