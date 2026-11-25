using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.InvoiceAudits.Commands.RecordInvoiceAudit;

/// <summary>
/// Validator for RecordInvoiceAuditCommand.
/// </summary>
public class RecordInvoiceAuditCommandValidator : AbstractValidator<RecordInvoiceAuditCommand>
{
    public RecordInvoiceAuditCommandValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty()
            .WithMessage(PaymentMessages.PaymentNotFound)
            .WithErrorCode(ErrorCodes.PaymentNotFound);

        RuleFor(x => x.Action)
            .IsInEnum()
            .WithMessage(PaymentMessages.AuditActionRequired)
            .WithErrorCode(ErrorCodes.AuditActionRequired);

        RuleFor(x => x.Details)
            .MaximumLength(2000)
            .When(x => !string.IsNullOrEmpty(x.Details));

        RuleFor(x => x.ActorEmail)
            .EmailAddress()
            .When(x => !string.IsNullOrEmpty(x.ActorEmail));

        RuleFor(x => x.IpAddress)
            .MaximumLength(50)
            .When(x => !string.IsNullOrEmpty(x.IpAddress));

        RuleFor(x => x.UserAgent)
            .MaximumLength(500)
            .When(x => !string.IsNullOrEmpty(x.UserAgent));
    }
}

