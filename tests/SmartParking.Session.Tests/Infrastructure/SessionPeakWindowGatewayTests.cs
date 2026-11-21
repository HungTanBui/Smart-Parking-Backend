using System.Text.Json;
using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Queries.GetFeeEstimate;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Pricing;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Session.Tests.Infrastructure;

/// <summary>
/// How Session reads Parking's peak schedule: the snapshot mapper (NULL for an older Parking), the OccupySlot mapping,
/// the lot pricing gateway and the fee estimate that uses them.
/// </summary>
public class SessionPeakWindowGatewayTests
{
    private static readonly Guid LotId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    /// <summary>
    /// Wraps a response in a completed gRPC call.
    /// </summary>
    /// <typeparam name="T">Response type.</typeparam>
    /// <param name="response">Response.</param>
    /// <returns>The call.</returns>
    private static AsyncUnaryCall<T> Call<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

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
    /// Maps a tariff with the default numbers and the given peak data.
    /// </summary>
    /// <param name="dynamic">dynamic_multiplier.</param>
    /// <param name="occupancy">occupancy_multiplier.</param>
    /// <param name="windows">Windows.</param>
    /// <returns>The snapshot.</returns>
    private static SessionPricingSnapshot Map(double dynamic, double occupancy, IEnumerable<PeakWindowMessage>? windows) =>
        SessionPricingSnapshotMapper.FromTariff(15, 15, 90, 30_000, 10_000, 50_000, 720, 75_000, "22:00", "06:00",
            dynamicMultiplier: dynamic, occupancyMultiplier: occupancy, peakWindows: windows);

    /// <summary>An occupancy_multiplier of 0, NaN or below means an older Parking: NULL windows, NULL occupancy.</summary>
    /// <param name="occupancy">Value sent.</param>
    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void FromTariff_OlderParking_GivesNullPeakData(double occupancy)
    {
        var snapshot = Map(1.2, occupancy, [Msg("17:00", "19:00", 1.2, 1)]);

        snapshot.PeakWindows.Should().BeNull();
        snapshot.OccupancyMultiplier.Should().BeNull();
        snapshot.DynamicMultiplier.Should().Be(1.2m);
    }

    /// <summary>A new Parking with no windows gives an empty list (not NULL) and the occupancy value.</summary>
    [Fact]
    public void FromTariff_NewParkingWithoutWindows_GivesEmptyList()
    {
        var snapshot = Map(1.0, 1.0, null);

        snapshot.PeakWindows.Should().NotBeNull().And.BeEmpty();
        snapshot.OccupancyMultiplier.Should().Be(1.0m);
    }

    /// <summary>Windows are parsed, bad ones skipped, occupancy rounded to 2 decimals and capped at 1.5.</summary>
    [Fact]
    public void FromTariff_ParsesWindows_ClampsOccupancy()
    {
        var snapshot = Map(1.3, 2.0, [Msg("17:00", "19:00", 1.2, 1, 2, 3, 4, 5), Msg("xx", "19:00", 1.2, 1)]);
        var rounded = Map(1.3, 1.256, []);

        snapshot.PeakWindows.Should().ContainSingle().Which.IsoDays.Should().Equal(1, 2, 3, 4, 5);
        snapshot.OccupancyMultiplier.Should().Be(1.5m);
        rounded.OccupancyMultiplier.Should().Be(1.26m);
    }

    /// <summary>OccupySlot maps the new fields into the snapshot and keeps dynamic_multiplier's meaning.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_MapsPeakWindowsAndOccupancy()
    {
        var response = new OccupySlotResponse
        {
            Success = true, FirstBlockMinutes = 90, FirstBlockPriceVnd = 30_000, HourlyPriceVnd = 10_000, OvernightFeeVnd = 50_000,
            DynamicMultiplier = 1.3, OccupancyMultiplier = 1.3
        };
        response.PeakWindows.Add(Msg("17:00", "19:00", 1.2, 1, 2, 3, 4, 5));
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(c => c.OccupySlotAsync(It.IsAny<OccupySlotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(response));
        var gateway = new ParkingLotGrpcGateway(client.Object, NullLogger<ParkingLotGrpcGateway>.Instance);

        var result = await gateway.OccupySlotAsync(LotId, "A01", "51A-12345", Guid.NewGuid());

        result.Pricing.DynamicMultiplier.Should().Be(1.3m);
        result.Pricing.OccupancyMultiplier.Should().Be(1.3m);
        result.Pricing.PeakWindows.Should().ContainSingle().Which.Multiplier.Should().Be(1.2m);
    }

    /// <summary>An older Parking's OccupySlot response (no occupancy field) gives NULL windows so the old rule still bills.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_OlderParking_GivesNullWindows()
    {
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(c => c.OccupySlotAsync(It.IsAny<OccupySlotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new OccupySlotResponse { Success = true, DynamicMultiplier = 1.2, FirstBlockMinutes = 90 }));
        var gateway = new ParkingLotGrpcGateway(client.Object, NullLogger<ParkingLotGrpcGateway>.Instance);

        var result = await gateway.OccupySlotAsync(LotId, "A01", "51A-12345", Guid.NewGuid());

        result.Pricing.PeakWindows.Should().BeNull();
        result.Pricing.DynamicMultiplier.Should().Be(1.2m);
    }

    /// <summary>The lot pricing gateway maps peak_windows next to the tariff.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task LotPricingGateway_MapsPeakWindows()
    {
        var response = new GetLotPricingResponse
        {
            Found = true, HasTariff = true, ParkingLotId = LotId.ToString(), FirstBlockMinutes = 90, FirstBlockPriceVnd = 30_000,
            HourlyPriceVnd = 10_000, OvernightFeeVnd = 50_000, OvernightStart = "22:00", OvernightEnd = "06:00", MaxDynamicMultiplier = 1.5
        };
        response.PeakWindows.Add(Msg("17:00", "19:00", 1.2, 1, 2, 3, 4, 5));
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(response));

        var result = await new LotPricingGrpcGateway(client.Object, NullLogger<LotPricingGrpcGateway>.Instance).GetLotPricingAsync(LotId);

        result.PeakWindows.Should().ContainSingle().Which.End.Should().Be(new TimeOnly(19, 0));
    }

    /// <summary>
    /// Runs the estimate handler for a lot with the windows.
    /// </summary>
    /// <param name="windows">Windows of the lot.</param>
    /// <param name="entry">Entry UTC.</param>
    /// <param name="exit">Exit UTC.</param>
    /// <returns>The estimate.</returns>
    private static Task<FeeEstimateDto> Estimate(IReadOnlyList<PeakWindowSpec> windows, DateTime entry, DateTime exit)
    {
        var gateway = new Mock<ILotPricingGateway>();
        gateway.Setup(g => g.GetLotPricingAsync(LotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotPricingResult(true, true, LotId, SessionPricingSnapshot.Default, 1.5m, PeakWindows: windows));
        return new GetFeeEstimateQueryHandler(gateway.Object).Handle(new GetFeeEstimateQuery(LotId, entry, exit), CancellationToken.None);
    }

    /// <summary>The estimate equals the check-out fee of a session with the same windows (row 1: 47.000) and lists the lines.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Estimate_EqualsCheckoutFee_AndExplainsThePeak()
    {
        var c = Get("1");

        var dto = await Estimate([K1], c.EntryUtc, c.ExitUtc);

        dto.FeeVnd.Should().Be(47_000);
        dto.FeeVnd.Should().Be(SessionFeeCalculator.Calculate(
            c.EntryUtc, c.ExitUtc, SessionPricingSnapshot.Default with { PeakWindows = [K1], OccupancyMultiplier = 1.0m }).FeeVnd);
        dto.PeakLines.Should().ContainSingle().Which.Amount.Should().Be(7_000);
        dto.Breakdown.PeakSurchargeVnd.Should().Be(7_000);
        dto.Breakdown.PeakMinutes.Should().Be(105);
        dto.Breakdown.Blocks.Should().HaveCount(2);
        dto.Breakdown.BaseFeeVnd.Should().Be(40_000);
    }

    /// <summary>A lot without windows gives empty lines (not null) and no surcharge; the JSON uses the contract names.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Estimate_WithoutWindows_HasEmptyLines_AndContractJsonNames()
    {
        var c = Get("4");

        var dto = await Estimate([], c.EntryUtc, c.ExitUtc);

        dto.FeeVnd.Should().Be(40_000);
        dto.PeakLines.Should().NotBeNull().And.BeEmpty();
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(dto, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        json.RootElement.TryGetProperty("peakLines", out _).Should().BeTrue();
        var breakdown = json.RootElement.GetProperty("breakdown");
        foreach (var key in new[] { "peakSurchargeVnd", "peakMinutes", "blocks" })
        {
            breakdown.TryGetProperty(key, out _).Should().BeTrue(key);
        }
    }

    /// <summary>A nearly-full state is unknown before entry, so the estimate never adds it and ignores the old multiplier.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Estimate_NeverAddsNearlyFull()
    {
        var c = Get("12");

        var dto = await Estimate([K1], c.EntryUtc, c.ExitUtc);

        dto.FeeVnd.Should().Be(47_000);
        dto.PeakLines.Should().OnlyContain(l => l.Kind == "Peak");
    }
}
