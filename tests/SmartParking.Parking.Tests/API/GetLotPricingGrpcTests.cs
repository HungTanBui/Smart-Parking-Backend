using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Parking.Tests.API;

/// <summary>GetLotPricing gives Session the tariff in force for a lot, used by the fee estimate API.</summary>
public class GetLotPricingGrpcTests
{
    private readonly Mock<IParkingLotRepository> _lots = new();
    private readonly Mock<ILotPricingRepository> _pricing = new();
    private readonly ParkingLotGrpcService _service;
    private readonly ParkingLot _lot = ParkingLot.Create("LOT-FE", "Bãi ước tính", "1 Đường A", 20);

    public GetLotPricingGrpcTests()
    {
        _lots.Setup(r => r.GetSummaryAsync(_lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_lot);
        var sender = new Mock<ISender>();
        var handler = new GetLotPricingForGrpcHandler(_lots.Object, _pricing.Object);
        sender.Setup(s => s.Send(It.IsAny<GetLotPricingForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetLotPricingForGrpcQuery q, CancellationToken ct) => handler.Handle(q, ct));

        _service = new ParkingLotGrpcService(
            sender.Object,
            Mock.Of<ILogger<ParkingLotGrpcService>>());
    }

    [Fact]
    public async Task GetLotPricing_WhenLotHasTariff_ReturnsItsTerms()
    {
        var terms = PricingTerms.Default with
        {
            GraceMinutes = 10,
            FirstBlockPrice = 25_000,
            HourlyPrice = 0,
            OvernightStart = new TimeOnly(23, 0),
            MaxDynamicMultiplier = 1.4m
        };
        _pricing.Setup(r => r.GetEffectiveAsync(_lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(LotPricingPolicy.Create(_lot.Id, 3, DateTime.UtcNow.AddDays(-1), null, terms));

        var response = await _service.GetLotPricing(new GetLotPricingRequest { ParkingLotId = _lot.Id.ToString() }, new TestServerCallContext());

        Assert.True(response.Found);
        Assert.True(response.HasTariff);
        Assert.Equal(_lot.Id.ToString(), response.ParkingLotId);
        Assert.Equal(10, response.GraceMinutes);
        Assert.Equal(15, response.RoundingMinutes);
        Assert.Equal(90, response.FirstBlockMinutes);
        Assert.Equal(25_000, response.FirstBlockPriceVnd);
        Assert.Equal(0, response.HourlyPriceVnd);
        Assert.Equal(720, response.ExtendedBlockMinutes);
        Assert.Equal(75_000, response.ExtendedBlockPriceVnd);
        Assert.Equal(50_000, response.OvernightFeeVnd);
        Assert.Equal("23:00", response.OvernightStart);
        Assert.Equal("06:00", response.OvernightEnd);
        Assert.Equal(1.4, response.MaxDynamicMultiplier, 3);
        Assert.Equal(terms.MonthlyFee, response.MonthlyFeeVnd);
    }

    [Fact]
    public async Task GetLotPricing_WhenLotHasNoTariff_ReturnsDefaultTermsFlagged()
    {
        _pricing.Setup(r => r.GetEffectiveAsync(_lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LotPricingPolicy?)null);

        var response = await _service.GetLotPricing(new GetLotPricingRequest { ParkingLotId = _lot.Id.ToString() }, new TestServerCallContext());

        Assert.True(response.Found);
        Assert.False(response.HasTariff);
        Assert.Equal(30_000, response.FirstBlockPriceVnd);
        Assert.Equal(10_000, response.HourlyPriceVnd);
        Assert.Equal("22:00", response.OvernightStart);
        Assert.Equal(1.5, response.MaxDynamicMultiplier, 3);
        Assert.Equal(PricingTerms.Default.MonthlyFee, response.MonthlyFeeVnd);
    }

    [Fact]
    public async Task GetLotPricing_WhenLotDoesNotExist_ReturnsNotFound()
    {
        var response = await _service.GetLotPricing(
            new GetLotPricingRequest { ParkingLotId = Guid.NewGuid().ToString() }, new TestServerCallContext());

        Assert.False(response.Found);
    }

    [Fact]
    public async Task GetLotPricing_WhenLotIsInactive_ReturnsNotFound()
    {
        _lot.Deactivate(Guid.NewGuid());

        var response = await _service.GetLotPricing(new GetLotPricingRequest { ParkingLotId = _lot.Id.ToString() }, new TestServerCallContext());

        Assert.False(response.Found);
        _pricing.Verify(r => r.GetEffectiveAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("")]
    [InlineData("LOT-FE")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task GetLotPricing_WhenIdIsNotALotGuid_ReturnsNotFoundWithoutFallingBackToAnotherLot(string lotId)
    {
        var response = await _service.GetLotPricing(new GetLotPricingRequest { ParkingLotId = lotId }, new TestServerCallContext());

        Assert.False(response.Found);
        _lots.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        _lots.Verify(r => r.GetByCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
