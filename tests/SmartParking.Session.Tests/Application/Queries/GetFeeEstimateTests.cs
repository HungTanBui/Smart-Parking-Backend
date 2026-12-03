using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.API.Controllers;
using SmartParking.Session.API.Middlewares;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Queries.GetFeeEstimate;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Session.Tests.Application.Queries;

/// <summary>
/// Fee estimate API (handoff from Navi): the quote must equal what check-out charges for the same stay and tariff.
/// Times are written in Vietnam time and converted to UTC, because the overnight window is local.
/// </summary>
public class GetFeeEstimateTests
{
    private static readonly Guid LotId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private readonly Mock<ILotPricingGateway> _gateway = new();

    private static DateTime Vn(int hour, int minute = 0) =>
        new DateTime(2026, 11, 2, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);

    private void LotWith(SessionPricingSnapshot pricing, bool hasTariff = true, decimal maxMultiplier = 1.5m) =>
        _gateway.Setup(g => g.GetLotPricingAsync(LotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotPricingResult(true, hasTariff, LotId, pricing, maxMultiplier));

    private Task<FeeEstimateDto> Estimate(DateTime entryUtc, DateTime exitUtc) =>
        new GetFeeEstimateQueryHandler(_gateway.Object).Handle(new GetFeeEstimateQuery(LotId, entryUtc, exitUtc), CancellationToken.None);

    // The 13 cases of the handoff, default tariff (30.000đ / 90 min, 10.000đ / hour, 75.000đ / 720 min after 24h,
    // 50.000đ per night 22:00-06:00).
    [Theory]
    [InlineData(8, 0, 10, 0)]
    [InlineData(8, 0, 15, 0)]
    [InlineData(8, 0, 16, 30_000)]
    [InlineData(8, 0, 90, 30_000)]
    [InlineData(8, 0, 91, 40_000)]
    [InlineData(8, 0, 120, 40_000)]
    [InlineData(20, 0, 120, 40_000)]     // leaves at 22:00, the night has not started
    [InlineData(21, 0, 120, 90_000)]     // 1 night
    [InlineData(5, 30, 60, 80_000)]      // 1 night (05:30-06:00)
    [InlineData(18, 0, 13 * 60, 200_000)]
    [InlineData(8, 0, 24 * 60, 310_000)]
    [InlineData(8, 0, 30 * 60, 385_000)]
    [InlineData(20, 0, 36 * 60, 435_000)] // 2 nights
    public async Task Estimate_DefaultTariff_EqualsCheckOutFee(int hour, int minute, int stayMinutes, long expectedFee)
    {
        LotWith(SessionPricingSnapshot.Default);
        var entry = Vn(hour, minute);
        var exit = entry.AddMinutes(stayMinutes);

        var result = await Estimate(entry, exit);

        result.FeeVnd.Should().Be(expectedFee);
        result.FeeVnd.Should().Be(SessionFeeCalculator.Calculate(entry, exit, SessionPricingSnapshot.Default).FeeVnd);
        result.TotalMinutes.Should().Be(stayMinutes);
        result.Breakdown.BaseFeeVnd.Should().Be(
            result.Breakdown.FirstBlockFeeVnd + result.Breakdown.HourlyFeeVnd + result.Breakdown.ExtendedFeeVnd);
        (result.Breakdown.BaseFeeVnd + result.Breakdown.OvernightFeeVnd).Should().Be(result.FeeVnd);
    }

    [Fact]
    public async Task Estimate_TwoHoursFromNine_ExplainsEachPart()
    {
        LotWith(SessionPricingSnapshot.Default);
        var entry = Vn(21);

        var result = await Estimate(entry, entry.AddHours(2));

        result.LotId.Should().Be(LotId);
        result.FormattedDuration.Should().Be("02h 00m");
        result.Breakdown.Should().BeEquivalentTo(new FeeEstimateBreakdownDto(
            GraceApplied: false,
            BilledMinutes: 120,
            FirstBlockFeeVnd: 30_000,
            ExtraHours: 1,
            HourlyFeeVnd: 10_000,
            ExtendedBlocks: 0,
            ExtendedFeeVnd: 0,
            BaseFeeVnd: 40_000,
            OvernightPeriods: 1,
            OvernightFeeVnd: 50_000), o => o.Excluding(b => b.Blocks));
        // Contract 2026-11-20 5.5: the breakdown now also lists the base-fee blocks
        result.Breakdown.Blocks.Should().HaveCount(2);
        result.Pricing.HasTariff.Should().BeTrue();
        result.Pricing.FirstBlockMinutes.Should().Be(90);
        result.Pricing.OvernightStart.Should().Be("22:00");
        result.Pricing.MaxDynamicMultiplier.Should().Be(1.5m);
    }

    [Fact]
    public async Task Estimate_ThirtyHours_CountsExtendedBlock()
    {
        LotWith(SessionPricingSnapshot.Default);
        var entry = Vn(8);

        var result = await Estimate(entry, entry.AddHours(30));

        result.Breakdown.ExtraHours.Should().Be(23);
        result.Breakdown.ExtendedBlocks.Should().Be(1);
        result.Breakdown.ExtendedFeeVnd.Should().Be(75_000);
        result.Breakdown.OvernightPeriods.Should().Be(1);
    }

    [Fact]
    public async Task Estimate_WithinGrace_IsFree()
    {
        LotWith(SessionPricingSnapshot.Default);
        var entry = Vn(21, 50);

        var result = await Estimate(entry, entry.AddMinutes(15));

        result.FeeVnd.Should().Be(0);
        result.Breakdown.GraceApplied.Should().BeTrue();
        result.Breakdown.OvernightFeeVnd.Should().Be(0);
    }

    [Fact]
    public async Task Estimate_FreeLot_IsZero()
    {
        LotWith(SessionPricingSnapshot.Default with
        {
            FirstBlockPriceVnd = 0,
            HourlyPriceVnd = 0,
            ExtendedBlockPriceVnd = 0,
            OvernightFeeVnd = 0
        });
        var entry = Vn(21);

        var result = await Estimate(entry, entry.AddHours(30));

        result.FeeVnd.Should().Be(0);
    }

    [Fact]
    public async Task Estimate_IgnoresDynamicMultiplier_AndReportsTheCap()
    {
        LotWith(SessionPricingSnapshot.Default with { DynamicMultiplier = 1.3m }, maxMultiplier: 1.4m);
        var entry = Vn(8);

        var result = await Estimate(entry, entry.AddHours(2));

        result.FeeVnd.Should().Be(40_000);
        result.Pricing.MaxDynamicMultiplier.Should().Be(1.4m);
    }

    [Fact]
    public async Task Estimate_LotWithoutTariff_UsesDefaultTariffLikeCheckIn()
    {
        LotWith(SessionPricingSnapshot.Default, hasTariff: false);
        var entry = Vn(8);

        var result = await Estimate(entry, entry.AddHours(2));

        result.FeeVnd.Should().Be(40_000);
        result.Pricing.HasTariff.Should().BeFalse();
    }

    [Fact]
    public async Task Estimate_UnknownLot_ThrowsLotNotFound()
    {
        _gateway.Setup(g => g.GetLotPricingAsync(LotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotPricingResult(false, false, LotId, SessionPricingSnapshot.Default, 1.0m));

        var act = () => Estimate(Vn(8), Vn(10));

        var error = await act.Should().ThrowAsync<NotFoundException>();
        error.Which.ErrorCode.Should().Be("LOT_NOT_FOUND");
        ErrorExceptionHandler.GetStatusCode(error.Which).Should().Be(404);
    }

    [Fact]
    public async Task Estimate_ParkingDown_Returns500ServiceUnavailable()
    {
        _gateway.Setup(g => g.GetLotPricingAsync(LotId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException(FeeEstimateMessages.ParkingUnavailable));

        var act = () => Estimate(Vn(8), Vn(10));

        var error = await act.Should().ThrowAsync<ServiceUnavailableException>();
        var (status, body) = new ErrorExceptionHandler().HandleException(error.Which);
        status.Should().Be(500);
        body.ErrorCode.Should().Be(CommonErrorCodes.ServiceUnavailable);
        body.Message.Should().Be(FeeEstimateMessages.ParkingUnavailable);
    }

    [Fact]
    public void Validator_AcceptsUpToSeventyTwoHours()
    {
        var validator = new GetFeeEstimateQueryValidator();

        validator.Validate(new GetFeeEstimateQuery(LotId, Vn(8), Vn(8).AddHours(72))).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(1999, 12, 31)]
    [InlineData(2100, 1, 2)]
    [InlineData(1, 1, 1)]
    public void Validator_RejectsTimesOutOfRange(int year, int month, int day)
    {
        var validator = new GetFeeEstimateQueryValidator();
        var entry = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);

        var result = validator.Validate(new GetFeeEstimateQuery(LotId, entry, entry.AddHours(2)));

        result.IsValid.Should().BeFalse();
        result.Errors.Select(e => e.ErrorMessage).Should().Contain(FeeEstimateMessages.TimeOutOfRange);
    }

    [Theory]
    [InlineData(true, 0, FeeEstimateMessages.ExitMustBeAfterEntry)]
    [InlineData(true, -30, FeeEstimateMessages.ExitMustBeAfterEntry)]
    [InlineData(true, 7 * 24 * 60 + 1, FeeEstimateMessages.DurationTooLong)]
    [InlineData(false, 120, FeeEstimateMessages.LotIdRequired)]
    public void Validator_RejectsBadInput(bool withLot, int stayMinutes, string expectedMessage)
    {
        var validator = new GetFeeEstimateQueryValidator();
        var entry = Vn(8);

        var result = validator.Validate(new GetFeeEstimateQuery(withLot ? LotId : Guid.Empty, entry, entry.AddMinutes(stayMinutes)));

        result.IsValid.Should().BeFalse();
        result.Errors.Select(e => e.ErrorMessage).Should().ContainSingle().Which.Should().Be(expectedMessage);
    }

    [Theory]
    [InlineData("2026-11-05T01:00:00Z", "2026-11-05T01:00:00")]
    [InlineData("2026-11-05T08:00:00+07:00", "2026-11-05T01:00:00")]
    [InlineData("2026-11-05T01:00:00", "2026-11-05T01:00:00")]   // no offset = UTC, whatever the server time zone
    [InlineData("2026-11-05T08:00:00 07:00", "2026-11-05T01:00:00")]   // "+07:00" sent without URL encoding
    [InlineData(" 2026-11-05 08:00:00Z ", "2026-11-05T08:00:00")]
    public void ParseUtc_ReturnsUtc(string value, string expectedUtc)
    {
        var parsed = FeeEstimateController.ParseUtc(value, FeeEstimateMessages.EntryTimeInvalid);

        parsed.Kind.Should().Be(DateTimeKind.Utc);
        parsed.Should().Be(DateTime.SpecifyKind(DateTime.Parse(expectedUtc), DateTimeKind.Utc));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hôm nay")]
    [InlineData("2026-13-01T00:00:00Z")]
    [InlineData("0001-01-01T00:00:00+07:00")]
    public void ParseUtc_InvalidValue_ThrowsValidationError(string? value)
    {
        var act = () => FeeEstimateController.ParseUtc(value, FeeEstimateMessages.EntryTimeInvalid);

        var error = act.Should().Throw<BadRequestException>().Which;
        error.ErrorCode.Should().Be(CommonErrorCodes.ValidationError);
        error.Message.Should().Be(FeeEstimateMessages.EntryTimeInvalid);
    }

    [Fact]
    public async Task Gateway_MapsParkingTariff()
    {
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new GetLotPricingResponse
            {
                Found = true,
                HasTariff = true,
                ParkingLotId = LotId.ToString(),
                GraceMinutes = 10,
                RoundingMinutes = 15,
                FirstBlockMinutes = 60,
                FirstBlockPriceVnd = 0,
                HourlyPriceVnd = 12_000,
                OvernightFeeVnd = 40_000,
                ExtendedBlockMinutes = 720,
                ExtendedBlockPriceVnd = 70_000,
                OvernightStart = "23:00",
                OvernightEnd = "05:00",
                MaxDynamicMultiplier = 1.4
            }));

        var result = await new LotPricingGrpcGateway(client.Object, NullLogger<LotPricingGrpcGateway>.Instance).GetLotPricingAsync(LotId);

        result.Found.Should().BeTrue();
        result.HasTariff.Should().BeTrue();
        result.Pricing.Should().Be(new SessionPricingSnapshot(10, 15, 60, 0, 12_000, 40_000, 720, 70_000, "23:00", "05:00", 1.0m));
        result.MaxDynamicMultiplier.Should().Be(1.4m);
    }

    [Fact]
    public async Task Gateway_LotNotFound_ReturnsNotFound()
    {
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new GetLotPricingResponse { Found = false }));

        var result = await new LotPricingGrpcGateway(client.Object, NullLogger<LotPricingGrpcGateway>.Instance).GetLotPricingAsync(LotId);

        result.Found.Should().BeFalse();
    }

    [Fact]
    public async Task Gateway_ParkingDown_ThrowsServiceUnavailable()
    {
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "down")));

        var act = () => new LotPricingGrpcGateway(client.Object, NullLogger<LotPricingGrpcGateway>.Instance).GetLotPricingAsync(LotId);

        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }

    [Fact]
    public async Task Gateway_SetsADeadline()
    {
        DateTime? deadline = null;
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback<GetLotPricingRequest, Metadata?, DateTime?, CancellationToken>((_, _, d, _) => deadline = d)
            .Returns(Call(new GetLotPricingResponse { Found = false }));

        await new LotPricingGrpcGateway(client.Object, NullLogger<LotPricingGrpcGateway>.Instance).GetLotPricingAsync(LotId);

        deadline.Should().NotBeNull();
        deadline!.Value.Should().BeCloseTo(DateTime.UtcNow.Add(LotPricingGrpcGateway.CallTimeout), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Gateway_CallerCancelled_IsNotReportedAsParkingDown()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Cancelled, "cancelled")));

        var act = () => new LotPricingGrpcGateway(client.Object, NullLogger<LotPricingGrpcGateway>.Instance).GetLotPricingAsync(LotId, cts.Token);

        await act.Should().ThrowAsync<RpcException>();
    }

    [Fact]
    public async Task Estimate_FirstBlockLongerThanADay_StaysInFirstBlockLikeCheckOut()
    {
        var pricing = SessionPricingSnapshot.Default with { FirstBlockMinutes = 1500, FirstBlockPriceVnd = 100_000 };
        LotWith(pricing);
        var entry = Vn(8);
        var exit = entry.AddMinutes(1450);

        var result = await Estimate(entry, exit);

        result.Breakdown.ExtraHours.Should().Be(0);
        result.Breakdown.ExtendedBlocks.Should().Be(0);
        result.Breakdown.BaseFeeVnd.Should().Be(100_000);
        result.FeeVnd.Should().Be(SessionFeeCalculator.Calculate(entry, exit, pricing).FeeVnd);
    }

    private static AsyncUnaryCall<T> Call<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });
}
