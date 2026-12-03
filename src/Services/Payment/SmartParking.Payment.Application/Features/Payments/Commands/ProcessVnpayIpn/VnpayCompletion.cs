using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;

/// <summary>
/// Maps a verified VNPAY callback to completion details, shared by the IPN and return handlers.
/// </summary>
public static class VnpayCompletion
{
    /// <summary>
    /// Builds completion details from a verified VNPAY callback.
    /// </summary>
    /// <param name="validation">The verified callback.</param>
    /// <returns>The completion details.</returns>
    public static PaymentCompletionDetails FromCallback(VnpayCallbackResult validation)
    {
        var bankInfo = !string.IsNullOrWhiteSpace(validation.BankCode) ? $" ({validation.BankCode})" : "";
        return new PaymentCompletionDetails(
            GatewayTransactionNo: validation.VnpayTransactionNo,
            BankCode: validation.BankCode,
            BankTranNo: validation.BankTranNo,
            CardType: validation.CardType,
            ResponseCode: validation.ResponseCode,
            PayDate: validation.PayDate,
            TopupDescription: $"Nạp tiền từ ngân hàng{bankInfo} qua VNPAY",
            PayerName: validation.BankCode ?? "Khách hàng");
    }

    /// <summary>
    /// Sends a best-effort completion notification for a confirmed VNPAY transaction.
    /// </summary>
    /// <param name="notificationSender">Optional notification sender.</param>
    /// <param name="transaction">The completed payment transaction.</param>
    /// <param name="logger">Logger instance for warning diagnostics.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous notification attempt.</returns>
    public static Task NotifyCompletedAsync(
        INotificationSender? notificationSender,
        PaymentTransaction transaction,
        ILogger logger,
        CancellationToken cancellationToken = default) =>
        notificationSender.SendSafeAsync(
            PaymentNotifications.ForCompletedTransaction(transaction),
            logger,
            cancellationToken);
}
