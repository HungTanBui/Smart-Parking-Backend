using System.Globalization;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Represents an in-app, Web Push, and/or email notification payload dispatched from the Payment service.
/// </summary>
/// <param name="UserId">Identifier of the recipient user.</param>
/// <param name="Category">Notification category (for example, <c>Payment</c>).</param>
/// <param name="Title">Short notification title.</param>
/// <param name="Body">Human-readable notification body.</param>
/// <param name="LinkUrl">Optional relative frontend route starting with <c>/</c>.</param>
/// <param name="ReferenceId">Optional related entity identifier (payment, booking, or session ID).</param>
/// <param name="DedupKey">Idempotency key deduplicated per recipient.</param>
/// <param name="SendEmail">Whether the Notification service should also dispatch an email.</param>
/// <param name="SendPush">Whether the Notification service should also dispatch a Web Push notification.</param>
/// <param name="Priority">Notification priority (<c>Normal</c> or <c>High</c>).</param>
public sealed record PaymentNotificationMessage(
    Guid UserId,
    string Category,
    string Title,
    string Body,
    string? LinkUrl,
    string? ReferenceId,
    string DedupKey,
    bool SendEmail,
    bool SendPush = true,
    string Priority = "Normal");

/// <summary>
/// Dispatches user-facing notifications to the Notification microservice.
/// </summary>
public interface INotificationSender
{
    /// <summary>
    /// Sends a notification message for a single recipient in a best-effort manner.
    /// </summary>
    /// <param name="message">The notification payload to deliver.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous send operation.</returns>
    Task SendAsync(PaymentNotificationMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// Factory and safe-dispatch helpers for Payment notification messages.
/// </summary>
public static class PaymentNotifications
{
    private static readonly CultureInfo ViVnCulture = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>
    /// Builds a payment completion notification for non-topup payments with an authenticated owner.
    /// </summary>
    /// <param name="tx">The completed payment transaction.</param>
    /// <returns>A <see cref="PaymentNotificationMessage"/>, or <c>null</c> when the transaction has no user or is a wallet top-up.</returns>
    public static PaymentNotificationMessage? PaymentCompleted(PaymentTransaction tx)
    {
        ArgumentNullException.ThrowIfNull(tx);

        if (!tx.UserId.HasValue || tx.UserId.Value == Guid.Empty || tx.PaymentType == PaymentType.WalletTopup)
        {
            return null;
        }

        var formattedAmount = tx.Amount.ToString("N0", ViVnCulture);
        var orderSummary = SanitizeOrderInfo(tx.OrderInfo);
        var body = string.IsNullOrEmpty(orderSummary)
            ? $"Giao dịch thanh toán {formattedAmount} đ đã hoàn tất thành công."
            : $"Giao dịch {orderSummary} với số tiền {formattedAmount} đ đã hoàn tất thành công.";

        return new PaymentNotificationMessage(
            UserId: tx.UserId.Value,
            Category: "Payment",
            Title: "Thanh toán thành công",
            Body: body,
            LinkUrl: "/history",
            ReferenceId: !string.IsNullOrWhiteSpace(tx.OrderReferenceId) ? tx.OrderReferenceId : tx.Id.ToString(),
            DedupKey: $"payment:{tx.Id}:completed",
            SendEmail: true,
            SendPush: true,
            Priority: "Normal");
    }

    /// <summary>
    /// Builds a wallet top-up completion notification for transactions with an authenticated owner.
    /// </summary>
    /// <param name="tx">The completed wallet top-up transaction.</param>
    /// <returns>A <see cref="PaymentNotificationMessage"/>, or <c>null</c> when the transaction has no user.</returns>
    public static PaymentNotificationMessage? WalletTopupCompleted(PaymentTransaction tx)
    {
        ArgumentNullException.ThrowIfNull(tx);

        if (!tx.UserId.HasValue || tx.UserId.Value == Guid.Empty)
        {
            return null;
        }

        var formattedAmount = tx.Amount.ToString("N0", ViVnCulture);
        return new PaymentNotificationMessage(
            UserId: tx.UserId.Value,
            Category: "Payment",
            Title: "Nạp tiền ví thành công",
            Body: $"Ví SPACEIN của bạn đã được cộng {formattedAmount} đ.",
            LinkUrl: "/wallet",
            ReferenceId: tx.Id.ToString(),
            DedupKey: $"payment:{tx.Id}:topup",
            SendEmail: false,
            SendPush: true,
            Priority: "Normal");
    }

    /// <summary>
    /// Builds either a wallet top-up or regular payment completion notification depending on <see cref="PaymentTransaction.PaymentType"/>.
    /// </summary>
    /// <param name="tx">The completed payment transaction.</param>
    /// <returns>A notification message, or <c>null</c> when no user is associated with the transaction.</returns>
    public static PaymentNotificationMessage? ForCompletedTransaction(PaymentTransaction tx)
    {
        ArgumentNullException.ThrowIfNull(tx);

        return tx.PaymentType == PaymentType.WalletTopup
            ? WalletTopupCompleted(tx)
            : PaymentCompleted(tx);
    }

    /// <summary>
    /// Builds a staged debt payment reminder notification for an unpaid completed parking session.
    /// </summary>
    /// <param name="userId">Recipient user identifier.</param>
    /// <param name="sessionId">Unpaid parking session identifier.</param>
    /// <param name="sessionCode">Human-readable session code.</param>
    /// <param name="amountVnd">Unpaid session fee in VND.</param>
    /// <param name="stage">Reminder stage (<c>r1</c>, <c>r2</c>, or <c>r3</c>).</param>
    /// <returns>A <see cref="PaymentNotificationMessage"/> configured for the requested reminder stage.</returns>
    public static PaymentNotificationMessage DebtReminder(
        Guid userId,
        Guid sessionId,
        string sessionCode,
        long amountVnd,
        string stage)
    {
        var normalizedStage = string.IsNullOrWhiteSpace(stage)
            ? "r1"
            : stage.Trim().ToLowerInvariant();
        if (normalizedStage is not ("r1" or "r2" or "r3"))
        {
            throw new ArgumentException("Debt reminder stage must be 'r1', 'r2', or 'r3'.", nameof(stage));
        }

        var displayCode = string.IsNullOrWhiteSpace(sessionCode)
            ? sessionId.ToString("N")[..8].ToUpperInvariant()
            : sessionCode.Trim();
        var formattedAmount = amountVnd.ToString("N0", ViVnCulture);

        var body = normalizedStage switch
        {
            "r3" => $"Thông báo cuối: Phiên gửi xe {displayCode} còn khoản phí {formattedAmount} đ chưa thanh toán. Vui lòng thanh toán ngay để tránh bị gián đoạn dịch vụ.",
            "r2" => $"Nhắc lần 2: Phiên gửi xe {displayCode} vẫn còn khoản phí {formattedAmount} đ chưa thanh toán. Vui lòng hoàn tất thanh toán.",
            _ => $"Phiên gửi xe {displayCode} có khoản phí {formattedAmount} đ chưa thanh toán. Vui lòng kiểm tra và thanh toán."
        };

        return new PaymentNotificationMessage(
            UserId: userId,
            Category: "Payment",
            Title: "Nhắc thanh toán phí gửi xe",
            Body: body,
            LinkUrl: "/history",
            ReferenceId: sessionId.ToString(),
            DedupKey: $"debt:{sessionId}:{normalizedStage}",
            SendEmail: true,
            SendPush: true,
            Priority: normalizedStage == "r3" ? "High" : "Normal");
    }

    /// <summary>
    /// Dispatches a notification safely without throwing if the sender is null, the message is null, or delivery fails.
    /// </summary>
    /// <param name="sender">Optional notification sender.</param>
    /// <param name="message">Optional notification message.</param>
    /// <param name="logger">Optional logger for warning diagnostics.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the best-effort notification attempt.</returns>
    public static async Task SendSafeAsync(
        this INotificationSender? sender,
        PaymentNotificationMessage? message,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        if (sender == null || message == null)
        {
            return;
        }

        try
        {
            await sender.SendAsync(message, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger?.LogWarning(
                ex,
                "Best-effort notification delivery failed for UserId {UserId}, DedupKey {DedupKey}.",
                message.UserId,
                message.DedupKey);
        }
    }

    private static string SanitizeOrderInfo(string? orderInfo)
    {
        if (string.IsNullOrWhiteSpace(orderInfo))
        {
            return string.Empty;
        }

        var trimmed = orderInfo.Trim();
        return trimmed.Length > 120 ? trimmed[..120] : trimmed;
    }
}
