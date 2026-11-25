using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Best-effort helper to auto-issue a payment receipt after a payment is committed without failing the payment flow.
/// </summary>
internal static class ReceiptIssuanceHelper
{
    /// <summary>
    /// Attempts to issue a receipt via MediatR when <paramref name="sender"/> is available, logging a warning on failure.
    /// </summary>
    /// <param name="sender">Optional MediatR sender.</param>
    /// <param name="logger">Caller logger.</param>
    /// <param name="command">Receipt issuance command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static async Task TryIssueReceiptAsync(
        ISender? sender,
        ILogger logger,
        CreateReceiptCommand command,
        CancellationToken cancellationToken)
    {
        if (sender == null)
        {
            return;
        }

        try
        {
            await sender.Send(command, cancellationToken);
        }
        catch (Exception ex)
        {
            // Payment ledger changes are already committed; receipt failures must not undo the payment.
            logger.LogWarning(ex, "Failed to auto-issue receipt for Payment {PaymentId}", command.PaymentId);
        }
    }
}
