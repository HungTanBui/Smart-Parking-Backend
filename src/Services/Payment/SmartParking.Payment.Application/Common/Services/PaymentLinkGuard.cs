using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Shared checks before any gateway payment link (VNPay, PayOS) is created.
/// </summary>
public static class PaymentLinkGuard
{
    /// <summary>
    /// The gateway takes the money before Booking sees it, so refuse links that could only end in a refund:
    /// a top-up pointing at a reservation (F1), or a deposit for a booking that is not Pending, expired,
    /// already paid or priced differently (F3, BUG-02, underpay). Any other payment type is refused (BK-02).
    /// </summary>
    /// <param name="walletRepository">Wallet repository for validating wallet top-up targets.</param>
    /// <param name="bookingGateway">Gateway to Booking Service for verifying booking/subscription order status and amount.</param>
    /// <param name="paymentRepository">Payment repository for checking whether the order was already paid.</param>
    /// <param name="paymentType">Requested payment category.</param>
    /// <param name="orderReferenceId">Target wallet, reservation, or subscription order identifier.</param>
    /// <param name="userId">Authenticated payer user ID.</param>
    /// <param name="amount">Requested payment amount in VND.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The associated parking lot ID when applicable; otherwise <c>null</c>.</returns>
    public static async Task<Guid?> EnsurePayableAsync(
        IWalletRepository walletRepository,
        IBookingServiceGateway bookingGateway,
        IPaymentRepository paymentRepository,
        PaymentType paymentType,
        string? orderReferenceId,
        Guid? userId,
        decimal amount,
        CancellationToken cancellationToken)
    {
        if (paymentType == PaymentType.WalletTopup)
        {
            if (userId is not Guid topupUser)
            {
                throw new BadRequestException(PaymentMessages.TopupReferenceInvalid, ErrorCodes.CODE_TOPUP_REFERENCE_INVALID);
            }

            var wallet = await walletRepository.GetByUserIdAsync(topupUser, cancellationToken);
            if (wallet == null || !string.Equals(orderReferenceId, wallet.Id.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                throw new BadRequestException(PaymentMessages.TopupReferenceInvalid, ErrorCodes.CODE_TOPUP_REFERENCE_INVALID);
            }

            return null;
        }

        if (paymentType is not (PaymentType.BookingDeposit or PaymentType.MonthlySubscription))
        {
            // Session fees and debts are collected by staff; a driver-chosen amount must never mark them paid (BK-02).
            throw new BadRequestException(PaymentMessages.PaymentTypeNotAllowed, ErrorCodes.CODE_PAYMENT_TYPE_NOT_ALLOWED);
        }

        if (!Guid.TryParse(orderReferenceId, out var bookingId))
        {
            throw new NotFoundException(PaymentMessages.BookingNotFound, ErrorCodes.CODE_BOOKING_NOT_FOUND);
        }

        var booking = await bookingGateway.GetBookingDetailsAsync(bookingId, cancellationToken)
            ?? throw new NotFoundException(PaymentMessages.BookingNotFound, ErrorCodes.CODE_BOOKING_NOT_FOUND);

        if (booking.UserId != Guid.Empty && userId.HasValue && booking.UserId != userId.Value)
        {
            throw new ForbiddenException(PaymentMessages.ForbiddenAccess, ErrorCodes.CODE_FORBIDDEN);
        }

        if (BookingDepositRefunds.HoldsDeposit(booking.Status))
        {
            throw new ConflictException(PaymentMessages.BookingAlreadyPaid, ErrorCodes.CODE_BOOKING_ALREADY_PAID);
        }

        if (!booking.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConflictException(PaymentMessages.BookingNotPayable, ErrorCodes.CODE_BOOKING_NOT_PAYABLE);
        }

        if (booking.IsHoldExpired || booking.HoldExpiresAt <= DateTime.UtcNow)
        {
            throw new BadRequestException(PaymentMessages.BookingExpired, ErrorCodes.CODE_BOOKING_EXPIRED);
        }

        if (amount != booking.TotalAmount)
        {
            throw new BadRequestException(PaymentMessages.BookingAmountMismatch, ErrorCodes.CODE_PAYMENT_AMOUNT_INVALID);
        }

        var paidBookingDeposit = await paymentRepository.GetCompletedByOrderReferenceIdAsync(
            orderReferenceId!, PaymentType.BookingDeposit, cancellationToken);
        var paidSubscriptionDeposit = await paymentRepository.GetCompletedByOrderReferenceIdAsync(
            orderReferenceId!, PaymentType.MonthlySubscription, cancellationToken);
        if ((paidBookingDeposit is { Count: > 0 }) || (paidSubscriptionDeposit is { Count: > 0 }))
        {
            throw new ConflictException(PaymentMessages.BookingAlreadyPaid, ErrorCodes.CODE_BOOKING_ALREADY_PAID);
        }

        return booking.ParkingLotId != Guid.Empty ? booking.ParkingLotId : null;
    }
}
