using MediatR;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.NotifyExpiringSubscriptions;

/// <summary>
/// Scans active monthly subscriptions nearing expiration and dispatches idempotent reminder notifications.
/// </summary>
public sealed record NotifyExpiringSubscriptionsCommand : IRequest<int>;
