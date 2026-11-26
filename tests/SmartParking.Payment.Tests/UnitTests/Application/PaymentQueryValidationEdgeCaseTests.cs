using FluentAssertions;
using FluentValidation;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptByPaymentId;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptHtmlByPaymentId;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceByPaymentId;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceHtmlByPaymentId;
using SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyPoints;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class PaymentQueryValidationEdgeCaseTests
{
    /// <summary>Checks a payment lookup validates its identifier without altering valid requests.</summary>
    /// <typeparam name="T">The query type.</typeparam>
    /// <param name="validator">The query validator.</param>
    /// <param name="invalid">A query with an empty identifier.</param>
    /// <param name="valid">A query with a usable identifier.</param>
    private static void AssertPaymentIdValidation<T>(IValidator<T> validator, T invalid, T valid)
    {
        var errors = validator.Validate(invalid).Errors;
        errors.Should().ContainSingle().Which.PropertyName.Should().Be("PaymentId");
        errors[0].ErrorMessage.Should().NotBeNullOrWhiteSpace();
        validator.Validate(valid).IsValid.Should().BeTrue();
    }

    /// <summary>Checks every receipt and VAT invoice query rejects an empty payment identifier.</summary>
    /// <param name="kind">The lookup being validated.</param>
    [Theory]
    [InlineData("receipt")]
    [InlineData("receiptHtml")]
    [InlineData("invoice")]
    [InlineData("invoiceHtml")]
    public void Validate_EmptyPaymentId_ReturnsFieldError(string kind)
    {
        switch (kind)
        {
            case "receipt": AssertPaymentIdValidation(new GetReceiptByPaymentIdQueryValidator(), new GetReceiptByPaymentIdQuery(Guid.Empty), new(Guid.NewGuid())); break;
            case "receiptHtml": AssertPaymentIdValidation(new GetReceiptHtmlByPaymentIdQueryValidator(), new GetReceiptHtmlByPaymentIdQuery(Guid.Empty), new(Guid.NewGuid())); break;
            case "invoice": AssertPaymentIdValidation(new GetVatInvoiceByPaymentIdQueryValidator(), new GetVatInvoiceByPaymentIdQuery(Guid.Empty), new(Guid.NewGuid())); break;
            default: AssertPaymentIdValidation(new GetVatInvoiceHtmlByPaymentIdQueryValidator(), new GetVatInvoiceHtmlByPaymentIdQuery(Guid.Empty), new(Guid.NewGuid())); break;
        }
    }

    /// <summary>Checks redemption point boundaries and owner identity are validated before wallet mutation.</summary>
    /// <param name="points">Requested points.</param>
    /// <param name="valid">Whether the amount is valid.</param>
    [Theory]
    [InlineData(-100, false)]
    [InlineData(0, false)]
    [InlineData(99, false)]
    [InlineData(101, false)]
    [InlineData(100, true)]
    [InlineData(200, true)]
    public void RedeemValidator_PointBoundary_ValidatesMinimumAndIncrement(int points, bool valid)
    {
        var validator = new RedeemLoyaltyPointsCommandValidator();
        var result = validator.Validate(new RedeemLoyaltyPointsCommand(Guid.NewGuid(), points));
        result.IsValid.Should().Be(valid);
        if (!valid) result.Errors.Should().Contain(e => e.PropertyName == "Points");
        validator.Validate(new RedeemLoyaltyPointsCommand(Guid.Empty, 100)).Errors.Should().ContainSingle().Which.PropertyName.Should().Be("UserId");
    }
}
