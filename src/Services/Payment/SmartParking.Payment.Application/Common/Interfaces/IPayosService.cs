using SmartParking.Payment.Application.Common.Models;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Service interface for interacting with the PayOS Open Banking VietQR payment gateway.
/// </summary>
public interface IPayosService
{
    /// <summary>
    /// Creates a payment link and QR code on the PayOS gateway.
    /// </summary>
    /// <param name="request">Request parameters including orderCode, amount, description, returnUrl, cancelUrl.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created payment link result containing checkoutUrl, qrCode, etc.</returns>
    Task<CreatePayosLinkResult> CreatePaymentLinkAsync(CreatePayosLinkRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifies the HMAC-SHA256 signature of an incoming PayOS webhook and returns parsed transaction data.
    /// </summary>
    /// <param name="payload">Raw webhook payload received from PayOS server.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Verified webhook transaction data.</returns>
    Task<PayosWebhookData> VerifyWebhookDataAsync(PayosWebhookPayload payload, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves current payment link status and details from PayOS by order code.
    /// </summary>
    /// <param name="orderCode">64-bit integer order code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment link details.</returns>
    Task<PayosPaymentLinkInfo> GetPaymentLinkInformationAsync(long orderCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels an existing PayOS payment link.
    /// </summary>
    /// <param name="orderCode">64-bit integer order code.</param>
    /// <param name="cancellationReason">Optional cancellation reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated payment link details.</returns>
    Task<PayosPaymentLinkInfo> CancelPaymentLinkAsync(long orderCode, string? cancellationReason = null, CancellationToken cancellationToken = default);
}
