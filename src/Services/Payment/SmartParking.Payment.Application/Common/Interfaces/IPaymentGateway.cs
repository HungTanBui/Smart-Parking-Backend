using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Strategy interface representing a payment provider gateway (VNPAY, PayOS, MoMo, ZaloPay).
/// </summary>
public interface IPaymentGateway
{
    /// <summary>
    /// Gets the payment method handled by this gateway implementation.
    /// </summary>
    PaymentMethod Method { get; }

    /// <summary>
    /// Builds the payment gateway redirection URL.
    /// </summary>
    /// <param name="request">Payment initialization request parameters.</param>
    /// <returns>Redirect URL for the client browser.</returns>
    string CreatePaymentUrl(VnpayPaymentRequest request);

    /// <summary>
    /// Validates the signature and extracts callback/IPN payload from gateway parameters.
    /// </summary>
    /// <param name="queryParameters">Key-value parameters received from gateway.</param>
    /// <returns>Parsing and validation result.</returns>
    VnpayCallbackResult ValidateCallback(IDictionary<string, string> queryParameters);
}

