namespace SmartParking.Payment.Application.Common.Models;

/// <summary>
/// Parameters for requesting a new PayOS payment link.
/// </summary>
public record CreatePayosLinkRequest(
    long OrderCode,
    int Amount,
    string Description,
    string ReturnUrl,
    string CancelUrl,
    string? BuyerName = null,
    string? BuyerEmail = null,
    string? BuyerPhone = null);

/// <summary>
/// Result returned after PayOS creates a payment link.
/// </summary>
public record CreatePayosLinkResult(
    string Bin,
    string AccountNumber,
    string AccountName,
    int Amount,
    string Description,
    long OrderCode,
    string Currency,
    string PaymentLinkId,
    string Status,
    string CheckoutUrl,
    string QrCode);

/// <summary>
/// Full Webhook notification payload received from PayOS server.
/// </summary>
public record PayosWebhookPayload(
    string Code,
    string Desc,
    PayosWebhookData? Data,
    string Signature);

/// <summary>
/// Inner transaction data extracted from verified PayOS webhook.
/// </summary>
public record PayosWebhookData(
    long OrderCode,
    int Amount,
    string Description,
    string? AccountNumber,
    string? Reference,
    string? TransactionDateTime,
    string? Currency,
    string? PaymentLinkId,
    string? Code,
    string? Desc);

/// <summary>
/// Information about an existing PayOS payment link.
/// </summary>
public record PayosPaymentLinkInfo(
    string Id,
    long OrderCode,
    int Amount,
    int AmountPaid,
    int AmountRemaining,
    string Status,
    string? CreatedAt,
    string? CanceledAt,
    string? CancellationReason);

