using FluentAssertions;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Services;
using SmartParking.Booking.Application.Interfaces;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Tests for <see cref="PaymentEvidenceVerifier"/>.
/// </summary>
public class PaymentEvidenceVerifierTests
{
    /// <summary>
    /// Verifies <see cref="PaymentEvidenceVerifier.VerifyCompletedPayment"/> rejects mismatched transaction IDs.
    /// </summary>
    [Fact]
    public void PaymentEvidenceVerifier_WhenTransactionIdMismatches_ThrowsBusinessRuleException()
    {
        var payment = new PaymentStatusInfo("Completed", 50_000, DateTime.UtcNow, Guid.NewGuid(), "BookingDeposit");

        Action act = () => PaymentEvidenceVerifier.VerifyCompletedPayment(
            payment,
            50_000,
            "BookingDeposit",
            expectedPaymentTransactionId: Guid.NewGuid());

        act.Should().Throw<BusinessRuleException>()
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_PAYMENT_NOT_COMPLETED);
    }
}
