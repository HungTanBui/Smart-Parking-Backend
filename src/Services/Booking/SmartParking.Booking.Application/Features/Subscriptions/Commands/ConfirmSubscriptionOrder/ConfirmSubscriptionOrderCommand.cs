using MediatR;
using SmartParking.Booking.Application.DTOs;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;

/// <summary>
/// Confirms payment for a subscription registration or renewal order.
/// </summary>
/// <param name="OrderId">The <c>SubscriptionOrder.Id</c>.</param>
/// <param name="PaidAmount">Optional paid amount in VND verified against the order amount.</param>
/// <param name="PaymentTransactionId">Optional payment transaction identifier.</param>
/// <param name="UserId">Optional caller user ID when invoked from the public API.</param>
public sealed record ConfirmSubscriptionOrderCommand(
    Guid OrderId,
    long? PaidAmount = null,
    Guid? PaymentTransactionId = null,
    Guid? UserId = null) : IRequest<SubscriptionDto>;
