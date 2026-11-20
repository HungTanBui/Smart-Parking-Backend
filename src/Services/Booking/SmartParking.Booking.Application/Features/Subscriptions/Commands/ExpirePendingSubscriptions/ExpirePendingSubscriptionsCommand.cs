using MediatR;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.ExpirePendingSubscriptions;

/// <summary>
/// Expires overdue pending subscription orders and ended active subscriptions.
/// </summary>
public sealed record ExpirePendingSubscriptionsCommand : IRequest<int>;
