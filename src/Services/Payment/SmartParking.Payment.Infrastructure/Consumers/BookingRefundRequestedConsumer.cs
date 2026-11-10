using MassTransit;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Events.Booking;

namespace SmartParking.Payment.Infrastructure.Consumers;

/// <summary>
/// Credits a booking payment back to the payer's wallet when the booking saga asks for it (ADR-001: every refund goes to the wallet).
/// Trusts only Payment's own record of the payment, never the amount or user in the message, and credits each payment
/// at most once: the check below plus a unique index on the refund reference.
/// </summary>
public class BookingRefundRequestedConsumer : IConsumer<BookingRefundRequested>
{
    private readonly IPaymentRepository _payments;
    private readonly IWalletRepository _wallets;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<BookingRefundRequestedConsumer> _logger;

    /// <summary>Creates the consumer.</summary>
    /// <param name="payments">Payment transactions.</param>
    /// <param name="wallets">Wallets.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger.</param>
    public BookingRefundRequestedConsumer(
        IPaymentRepository payments,
        IWalletRepository wallets,
        IUnitOfWork unitOfWork,
        ILogger<BookingRefundRequestedConsumer> logger)
    {
        _payments = payments;
        _wallets = wallets;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    /// <summary>
    /// Refunds the payment to its payer's wallet, or re-announces a refund already made.
    /// A request that does not match a completed booking payment is logged and dropped.
    /// A concurrent duplicate fails on the unique index and is retried, then finds the refund already made.
    /// </summary>
    /// <param name="context">The consume context.</param>
    public async Task Consume(ConsumeContext<BookingRefundRequested> context)
    {
        var request = context.Message;
        var ct = context.CancellationToken;
        var reference = request.PaymentId.ToString();

        var payment = await _payments.GetByIdAsync(request.PaymentId, ct);
        if (payment == null
            || payment.Status != PaymentStatus.Success
            || payment.PaymentType != PaymentType.BookingDeposit
            || !string.Equals(payment.OrderReferenceId, request.ReservationId.ToString(), StringComparison.OrdinalIgnoreCase)
            || payment.Amount != request.Amount
            || payment.UserId is not { } payerId)
        {
            _logger.LogError("Refund request for payment {PaymentId} / reservation {ReservationId} does not match a completed booking payment; nothing refunded",
                request.PaymentId, request.ReservationId);
            return;
        }

        if (await _wallets.HasRefundForReferenceAsync(reference, ct))
        {
            // Already credited (redelivery, or a second request for the same payment): only tell the saga again.
            await context.Publish(new BookingRefundedEvent(request.ReservationId, request.PaymentId, payerId, payment.Amount, DateTime.UtcNow), ct);
            return;
        }

        var wallet = await _wallets.GetByUserIdAsync(payerId, ct);
        if (wallet == null)
        {
            wallet = Wallet.Create(payerId);
            await _wallets.AddAsync(wallet, ct);
        }

        var balanceBefore = wallet.Balance;
        wallet.Refund(payment.Amount, $"Hoàn tiền đặt chỗ ({request.Reason})");
        await _wallets.UpdateAsync(wallet, ct);
        await _wallets.AddTransactionAsync(
            WalletTransaction.CreateRefund(wallet.Id, payerId, payment.Amount, balanceBefore, "Hoàn tiền đặt chỗ vào ví", reference),
            ct);

        var refundedAt = DateTime.UtcNow;
        // Published before SaveChanges so the event is written to the outbox in the same transaction as the credit.
        await context.Publish(new BookingRefundedEvent(request.ReservationId, request.PaymentId, payerId, payment.Amount, refundedAt), ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Refunded {Amount} VND of payment {PaymentId} to the wallet of {UserId} ({Reason})",
            payment.Amount, request.PaymentId, payerId, request.Reason);
    }
}
