using FluentAssertions;
using SmartParking.Booking.Application.Features.Reservations.Common;
using SmartParking.Booking.Application.Interfaces;
using Moq;

namespace SmartParking.Booking.Tests.Application;

public class ReservationVoucherEvaluatorTests
{
    [Fact]
    public async Task EvaluateAsync_Spacein20k_ShouldReturn20kWhenSubtotalMeetsMinOrder()
    {
        var (code, discount) = await ReservationVoucherEvaluator.EvaluateAsync(
            Guid.NewGuid(),
            "spacein20k",
            100_000,
            "Bãi xe nhiều tầng A",
            "wallet",
            null,
            CancellationToken.None);

        code.Should().Be("SPACEIN20K");
        discount.Should().Be(20_000);
    }

    [Fact]
    public async Task EvaluateAsync_RedeemedLoyaltyVoucher_ShouldVerifyViaPaymentClient()
    {
        var userId = Guid.NewGuid();
        var paymentClient = new Mock<IPaymentStatusClient>();
        paymentClient
            .Setup(c => c.ValidateLoyaltyVoucherAsync(userId, "SP20K-ABC123", 100_000, It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, 20_000L, (string?)null));

        var (code, discount) = await ReservationVoucherEvaluator.EvaluateAsync(
            userId,
            "sp20k-abc123",
            100_000,
            "Bãi xe nhiều tầng A",
            "wallet",
            paymentClient.Object,
            CancellationToken.None);

        code.Should().Be("SP20K-ABC123");
        discount.Should().Be(20_000);
    }
}
