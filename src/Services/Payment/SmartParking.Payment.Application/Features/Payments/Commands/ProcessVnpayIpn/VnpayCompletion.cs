using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;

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
}
