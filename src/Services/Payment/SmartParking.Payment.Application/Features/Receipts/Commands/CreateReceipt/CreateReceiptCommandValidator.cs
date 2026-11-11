using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;

/// <summary>
/// Validator for CreateReceiptCommand.
/// </summary>
public class CreateReceiptCommandValidator : AbstractValidator<CreateReceiptCommand>
{
    public CreateReceiptCommandValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty()
            .WithMessage(PaymentMessages.PaymentNotFound)
            .WithErrorCode(ErrorCodes.PaymentNotFound);

        RuleFor(x => x.PayerName)
            .MaximumLength(200)
            .When(x => !string.IsNullOrEmpty(x.PayerName));

        RuleFor(x => x.LicensePlate)
            .MaximumLength(20)
            .When(x => !string.IsNullOrEmpty(x.LicensePlate));

        RuleFor(x => x.ParkingLotName)
            .MaximumLength(200)
            .When(x => !string.IsNullOrEmpty(x.ParkingLotName));

        RuleFor(x => x.Notes)
            .MaximumLength(500)
            .When(x => !string.IsNullOrEmpty(x.Notes));
    }
}

