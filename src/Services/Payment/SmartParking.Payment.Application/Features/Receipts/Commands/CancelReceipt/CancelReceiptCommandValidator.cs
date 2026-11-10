using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Receipts.Commands.CancelReceipt;

/// <summary>
/// Validator for CancelReceiptCommand.
/// </summary>
public class CancelReceiptCommandValidator : AbstractValidator<CancelReceiptCommand>
{
    public CancelReceiptCommandValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty()
            .WithMessage(PaymentMessages.PaymentNotFound)
            .WithErrorCode(ErrorCodes.PaymentNotFound);

        RuleFor(x => x.CancellationReason)
            .NotEmpty()
            .WithMessage(PaymentMessages.CancellationReasonRequired)
            .WithErrorCode(ErrorCodes.CancellationReasonRequired)
            .MinimumLength(5)
            .WithMessage(PaymentMessages.CancellationReasonRequired)
            .WithErrorCode(ErrorCodes.CancellationReasonRequired)
            .MaximumLength(500);
    }
}

