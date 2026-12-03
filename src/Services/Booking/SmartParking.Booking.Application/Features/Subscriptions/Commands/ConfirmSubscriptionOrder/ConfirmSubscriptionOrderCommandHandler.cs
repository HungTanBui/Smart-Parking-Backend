using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Services;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;

/// <summary>
/// Handles confirming a subscription registration or renewal order once verified payment evidence exists.
/// </summary>
public class ConfirmSubscriptionOrderCommandHandler : IRequestHandler<ConfirmSubscriptionOrderCommand, SubscriptionDto>
{
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ConfirmSubscriptionOrderCommandHandler> _logger;
    private readonly IPaymentStatusClient? _payments;

    /// <summary>
    /// Initializes a new instance of <see cref="ConfirmSubscriptionOrderCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="payments">Optional Payment service client for verifying recorded payment evidence.</param>
    public ConfirmSubscriptionOrderCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        ILogger<ConfirmSubscriptionOrderCommandHandler> logger,
        IPaymentStatusClient? payments = null)
    {
        _subscriptionRepository = subscriptionRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _payments = payments;
    }

    /// <summary>
    /// Verifies payment evidence from Payment service, marks the order as paid, and activates or extends
    /// the parent monthly subscription idempotently.
    /// </summary>
    /// <param name="request">The confirmation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="SubscriptionDto"/>.</returns>
    public async Task<SubscriptionDto> Handle(ConfirmSubscriptionOrderCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var order = await _subscriptionRepository.GetOrderByIdAsync(request.OrderId, cancellationToken);
        if (order == null)
        {
            throw new NotFoundException(ErrorCodes.MSG_SUBSCRIPTION_ORDER_NOT_FOUND, ErrorCodes.CODE_SUBSCRIPTION_ORDER_NOT_FOUND);
        }

        if (request.UserId.HasValue && order.UserId != request.UserId.Value)
        {
            throw new NotFoundException(ErrorCodes.MSG_SUBSCRIPTION_ORDER_NOT_FOUND, ErrorCodes.CODE_SUBSCRIPTION_ORDER_NOT_FOUND);
        }

        var subscription = order.MonthlySubscription;

        if (order.Status == SubscriptionOrderStatus.Paid)
        {
            if (request.PaymentTransactionId.HasValue &&
                order.PaymentTransactionId.HasValue &&
                order.PaymentTransactionId.Value != request.PaymentTransactionId.Value)
            {
                throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_NOT_PENDING, ErrorCodes.CODE_RESERVATION_NOT_PENDING);
            }

            return SubscriptionDto.FromEntity(subscription, now);
        }

        if (order.Status != SubscriptionOrderStatus.Pending || order.IsHoldExpired(now))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_NOT_PENDING, ErrorCodes.CODE_RESERVATION_NOT_PENDING);
        }

        if (request.PaidAmount.HasValue && request.PaidAmount.Value != order.Amount)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_AMOUNT_MISMATCH, ErrorCodes.CODE_PAYMENT_AMOUNT_MISMATCH);
        }

        // Public REST calls must never activate a monthly subscription without Payment Service confirmation.
        if (request.UserId.HasValue && _payments == null)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_NOT_COMPLETED, ErrorCodes.CODE_PAYMENT_NOT_COMPLETED);
        }

        var verifiedPaymentId = request.PaymentTransactionId;
        if (_payments != null)
        {
            var evidence = await _payments.GetPaymentEvidenceAsync(
                order.Id,
                "MonthlySubscription",
                request.PaymentTransactionId,
                cancellationToken);

            verifiedPaymentId = PaymentEvidenceVerifier.VerifyCompletedPayment(
                evidence,
                order.Amount,
                "MonthlySubscription",
                request.PaymentTransactionId);
        }

        order.MarkAsPaid(verifiedPaymentId, now);

        if (order.OrderType == SubscriptionOrderType.Registration)
        {
            subscription.Activate(now);

            if (subscription.PlanType == SubscriptionPlanType.Fixed &&
                subscription.SlotId.HasValue &&
                subscription.StartDate <= now.AddMinutes(15))
            {
                var holdResult = await _parkingSlotGateway.HoldSlotAsync(
                    subscription.SlotId.Value,
                    subscription.Id,
                    subscription.EndDate,
                    subscription.UserId,
                    subscription.PlateNumber,
                    cancellationToken);

                if (!holdResult.Success)
                {
                    _logger.LogWarning("Parking HoldSlotAsync returned false for SubscriptionId={SubscriptionId}: {Reason}",
                        subscription.Id, holdResult.Message);
                }
            }
        }
        else
        {
            subscription.ApplyRenewal(order.Months, order.NewEndDate, order.Amount, now);

            if (subscription.PlanType == SubscriptionPlanType.Fixed &&
                subscription.SlotId.HasValue &&
                subscription.StartDate <= now.AddMinutes(15))
            {
                await _parkingSlotGateway.HoldSlotAsync(
                    subscription.SlotId.Value,
                    subscription.Id,
                    subscription.EndDate,
                    subscription.UserId,
                    subscription.PlateNumber,
                    cancellationToken);
            }
        }

        _subscriptionRepository.UpdateOrder(order);
        _subscriptionRepository.Update(subscription);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return SubscriptionDto.FromEntity(subscription, now);
    }
}
