using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Domain.ValueObjects;
using SmartParking.Booking.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Booking.Tests.Infrastructure;

/// <summary>
/// The gateway maps Parking's tariff and weekly peak schedule into <see cref="PricingTerms"/>: no at_utc any more,
/// prices of 0 are kept (Q7), unusable windows are dropped with a warning.
/// </summary>
public class ParkingSlotGatewayPeakWindowsTests
{
    private readonly Mock<ParkingLotGrpc.ParkingLotGrpcClient> _client = new();
    private readonly Mock<ILogger<ParkingSlotGateway>> _logger = new();
    private readonly ParkingSlotGateway _gateway;

    /// <summary>
    /// Creates the gateway over a mocked gRPC client.
    /// </summary>
    public ParkingSlotGatewayPeakWindowsTests()
    {
        _gateway = new ParkingSlotGateway(_client.Object, _logger.Object);
    }

    /// <summary>
    /// Wraps a response in a completed gRPC call.
    /// </summary>
    /// <typeparam name="T">Response type.</typeparam>
    /// <param name="response">Response.</param>
    /// <returns>The call.</returns>
    private static AsyncUnaryCall<T> Call<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    /// <summary>
    /// Builds a found response with the default prices.
    /// </summary>
    /// <returns>The response.</returns>
    private static GetLotPricingResponse Response() => new()
    {
        Found = true, HasTariff = true, FirstBlockMinutes = 90, FirstBlockPriceVnd = 30_000, HourlyPriceVnd = 10_000,
        ExtendedBlockMinutes = 720, ExtendedBlockPriceVnd = 75_000, OvernightFeeVnd = 50_000,
        OvernightStart = "22:00", OvernightEnd = "06:00", MaxDynamicMultiplier = 1.5
    };

    /// <summary>
    /// Builds a window message.
    /// </summary>
    /// <param name="start">Start text.</param>
    /// <param name="end">End text.</param>
    /// <param name="multiplier">Multiplier.</param>
    /// <param name="days">ISO days.</param>
    /// <returns>The message.</returns>
    private static PeakWindowMessage Msg(string start, string end, double multiplier, params int[] days)
    {
        var m = new PeakWindowMessage { Start = start, End = end, Multiplier = multiplier };
        m.IsoDays.AddRange(days);
        return m;
    }

    /// <summary>
    /// Makes Parking answer with the response.
    /// </summary>
    /// <param name="response">The response.</param>
    private void GivenParking(GetLotPricingResponse response) =>
        _client.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(response));

    /// <summary>The weekly schedule is mapped window by window.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_MapsPeakWindows()
    {
        var response = Response();
        response.PeakWindows.Add(Msg("17:00", "19:00", 1.2, 1, 2, 3, 4, 5));
        response.PeakWindows.Add(Msg("22:00", "02:00", 1.3, 6, 7));
        GivenParking(response);

        var terms = await _gateway.GetLotPricingAsync(Guid.NewGuid(), CancellationToken.None);

        terms.PeakWindows.Should().HaveCount(2);
        terms.PeakWindows[0].Start.Should().Be(new TimeOnly(17, 0));
        terms.PeakWindows[0].IsoDays.Should().Equal(1, 2, 3, 4, 5);
        terms.PeakWindows[0].Multiplier.Should().Be(1.2m);
        terms.PeakWindows[1].CrossesMidnight.Should().BeTrue();
        terms.PeakWindows[1].IsoDays.Should().Equal(6, 7);
    }

    /// <summary>Unusable windows are skipped, the rest kept, and a warning is logged.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_SkipsInvalidWindows_AndWarns()
    {
        var response = Response();
        response.PeakWindows.Add(Msg("7pm", "19:00", 1.2, 1));
        response.PeakWindows.Add(Msg("17:00", "19:00", 1.2));
        response.PeakWindows.Add(Msg("17:00", "19:00", double.NaN, 1));
        response.PeakWindows.Add(Msg("07:00", "09:00", 1.2, 1));
        GivenParking(response);

        var terms = await _gateway.GetLotPricingAsync(Guid.NewGuid(), CancellationToken.None);

        terms.PeakWindows.Should().ContainSingle().Which.Start.Should().Be(new TimeOnly(7, 0));
        _logger.Verify(l => l.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.AtLeastOnce);
    }

    /// <summary>An older Parking sends no windows: none are used.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_WithoutWindows_HasEmptySchedule()
    {
        GivenParking(Response());

        var terms = await _gateway.GetLotPricingAsync(Guid.NewGuid(), CancellationToken.None);

        terms.PeakWindows.Should().BeEmpty();
    }

    /// <summary>The request carries only the lot id: the old at_utc and peak_multiplier_at are gone and their numbers reserved.</summary>
    [Fact]
    public void Proto_OldPeakFieldsAreRemovedAndNewOnesPresent()
    {
        typeof(GetLotPricingRequest).GetProperty("AtUtc").Should().BeNull();
        typeof(GetLotPricingResponse).GetProperty("PeakMultiplierAt").Should().BeNull();
        GetLotPricingRequest.Descriptor.FindFieldByNumber(2).Should().BeNull();
        GetLotPricingResponse.Descriptor.FindFieldByNumber(15).Should().BeNull();
        GetLotPricingResponse.Descriptor.FindFieldByNumber(16).Name.Should().Be("peak_windows");
    }

    /// <summary>The lot cap is rounded to 2 decimals; a missing or below-1 cap becomes 1.5.</summary>
    /// <param name="sent">Value from Parking.</param>
    /// <param name="expected">Cap in the terms.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(1.4, 1.4)]
    [InlineData(0.0, 1.5)]
    [InlineData(0.9, 1.5)]
    [InlineData(1.456, 1.46)]
    public async Task GetLotPricing_MapsMaxMultiplier(double sent, double expected)
    {
        var response = Response();
        response.MaxDynamicMultiplier = sent;
        GivenParking(response);

        var terms = await _gateway.GetLotPricingAsync(Guid.NewGuid(), CancellationToken.None);

        terms.MaxDynamicMultiplier.Should().Be((decimal)expected);
    }

    /// <summary>Q7: a price of 0 is kept; negative prices and non-positive minutes use the defaults.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_KeepsZeroPrices_DefaultsNegativeAndMinutes()
    {
        var response = Response();
        response.FirstBlockPriceVnd = 0;
        response.HourlyPriceVnd = 0;
        response.ExtendedBlockPriceVnd = -5;
        response.FirstBlockMinutes = 0;
        GivenParking(response);

        var terms = await _gateway.GetLotPricingAsync(Guid.NewGuid(), CancellationToken.None);

        terms.FirstBlockPrice.Should().Be(0);
        terms.HourlyPrice.Should().Be(0);
        terms.ExtendedBlockPrice.Should().Be(75_000);
        terms.FirstBlockMinutes.Should().Be(90);
    }

    /// <summary>Lot not found or Parking down: fails closed with <see cref="ServiceUnavailableException"/> so no wrong tariff is billed.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetLotPricing_NotFoundOrDown_ThrowsServiceUnavailable()
    {
        GivenParking(new GetLotPricingResponse { Found = false });
        await FluentActions.Invoking(() => _gateway.GetLotPricingAsync(Guid.NewGuid(), CancellationToken.None))
            .Should().ThrowAsync<ServiceUnavailableException>();

        _client.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "down")));
        await FluentActions.Invoking(() => _gateway.GetLotPricingAsync(Guid.NewGuid(), CancellationToken.None))
            .Should().ThrowAsync<ServiceUnavailableException>();
    }
}
