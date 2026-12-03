using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationQuote;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;
using SmartParking.Shared.Pricing;
using SmartParking.Booking.Tests.Pricing;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// The quote and the created reservation use one pricing function: same amount, surcharge and peak minutes for every
/// table row; DTO fields follow the contract; monthly is unchanged; a free lot is free; Parking down means the default
/// tariff without windows.
/// </summary>
public class ReservationSegmentedPricingHandlerTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _lotId = Guid.NewGuid();
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly Mock<IParkingSlotGateway> _gateway = new();
    private readonly Mock<IReservationRepository> _repo = new();
    private Reservation? _saved;

    /// <summary>A clock frozen at an instant.</summary>
    private sealed class FixedClock : TimeProvider
    {
        private readonly DateTime _utc;

        /// <summary>
        /// Creates the clock.
        /// </summary>
        /// <param name="utc">The frozen instant.</param>
        public FixedClock(DateTime utc) => _utc = utc;

        /// <summary>
        /// Gets the frozen instant.
        /// </summary>
        /// <returns>The instant.</returns>
        public override DateTimeOffset GetUtcNow() => new(_utc, TimeSpan.Zero);
    }

    /// <summary>
    /// Arranges a free slot and the repository stub.
    /// </summary>
    public ReservationSegmentedPricingHandlerTests()
    {
        _gateway.Setup(g => g.HasAcceptedLotPolicyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _gateway.Setup(g => g.GetBookableSlotAsync(_slotId, _lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                _slotId, "A-01", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "car4", "Available", _lotId, "Bãi A", true, true, string.Empty));
        _repo.Setup(r => r.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()))
            .Callback<Reservation, CancellationToken>((r, _) => _saved = r)
            .Returns(Task.CompletedTask);
    }

    /// <summary>
    /// Makes Parking answer with the given terms.
    /// </summary>
    /// <param name="terms">Terms returned for the lot.</param>
    private void GivenTerms(PricingTerms terms) =>
        _gateway.Setup(g => g.GetLotPricingAsync(_lotId, It.IsAny<CancellationToken>())).ReturnsAsync(terms);

    /// <summary>
    /// Builds the quote handler. The quote has no clock: it prices the given times only (contract 4.4).
    /// </summary>
    /// <returns>The handler.</returns>
    private GetReservationQuoteQueryHandler QuoteHandler() => new(_gateway.Object);

    /// <summary>
    /// Builds the create handler with the same clock.
    /// </summary>
    /// <returns>The handler.</returns>
    private CreatePendingReservationCommandHandler CreateHandler() =>
        new(_repo.Object, _gateway.Object, new Mock<IUnitOfWork>().Object, new Mock<INotificationSender>().Object,
            NullLogger<CreatePendingReservationCommandHandler>.Instance, new Mock<ISessionActivityClient>().Object,
            timeProvider: new FixedClock(new DateTime(2026, 11, 20, 3, 0, 0, DateTimeKind.Utc)));

    /// <summary>
    /// Builds the create command.
    /// </summary>
    /// <param name="start">Start UTC.</param>
    /// <param name="end">End UTC.</param>
    /// <param name="type">Booking type.</param>
    /// <returns>The command.</returns>
    private CreatePendingReservationCommand CreateCommand(DateTime start, DateTime end, string type = "Hourly") =>
        new(_userId, _lotId, _slotId, "51A-12345", "car4", start, end, type);

    /// <summary>Quote and create agree on amount, surcharge and peak minutes for every booking row.</summary>
    /// <param name="id">Row id.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [MemberData(nameof(SegmentedPricingCases.BookingRowIds), MemberType = typeof(SegmentedPricingCases))]
    public async Task QuoteAndCreate_AgreeForEveryTableRow(string id)
    {
        var c = Get(id);
        GivenTerms(PricingTerms.Default with
        {
            FirstBlockPrice = c.Tariff.FirstBlockPrice, HourlyPrice = c.Tariff.HourlyPrice,
            ExtendedBlockPrice = c.Tariff.ExtendedBlockPrice, OvernightFee = c.Tariff.OvernightFee,
            PeakWindows = c.Windows, MaxDynamicMultiplier = c.MaxMultiplier
        });
        var peakMinutes = c.ExpectedLines.Where(l => l.Kind == PeakLineKind.Peak).Sum(l => l.Minutes);

        var quote = await QuoteHandler().Handle(new GetReservationQuoteQuery(_lotId, c.EntryUtc, c.ExitUtc), CancellationToken.None);
        var dto = await CreateHandler().Handle(CreateCommand(c.EntryUtc, c.ExitUtc), CancellationToken.None);

        _saved.Should().NotBeNull();
        quote.TotalAmount.Should().Be(c.ExpectedTotal);
        dto.TotalAmount.Should().Be(c.ExpectedTotal);
        _saved!.TotalAmount.Should().Be(c.ExpectedTotal);
        quote.PeakSurcharge.Should().Be(c.ExpectedSurcharge);
        dto.PeakSurcharge.Should().Be(c.ExpectedSurcharge);
        _saved.PeakSurchargeVnd.Should().Be(c.ExpectedSurcharge);
        quote.PeakMinutes.Should().Be(peakMinutes);
        dto.PeakMinutes.Should().Be(peakMinutes);
        _saved.PeakMinutes.Should().Be(peakMinutes);
        (quote.BaseAmount + quote.PeakSurcharge + quote.OvernightAmount).Should().Be(quote.TotalAmount);
        quote.BaseAmount.Should().Be(c.ExpectedBase);
        quote.OvernightAmount.Should().Be(c.ExpectedOvernightFee);
        quote.PeakLines!.Sum(l => l.Amount).Should().Be(quote.PeakSurcharge);
    }

    /// <summary>The quote of row 1 carries the lines and blocks of the contract JSON sample.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Quote_RowOne_HasPeakLineAndBlocks()
    {
        var c = Get("1");
        GivenTerms(PricingTerms.Default with { PeakWindows = c.Windows });

        var quote = await QuoteHandler().Handle(new GetReservationQuoteQuery(_lotId, c.EntryUtc, c.ExitUtc), CancellationToken.None);

        quote.BookingType.Should().Be("Hourly");
        quote.TotalHours.Should().Be(2.0);
        quote.HourlyRate.Should().Be(10_000);
        quote.OvernightPeriods.Should().Be(0);
        var line = quote.PeakLines!.Should().ContainSingle().Subject;
        line.Kind.Should().Be("Peak");
        line.Label.Should().Be("Giờ cao điểm 17:00–19:00 (T2 23/11)");
        line.Start.Should().Be(Vn(23, 17, 0));
        line.End.Should().Be(Vn(23, 18, 45));
        (line.ScheduleStart, line.ScheduleEnd, line.Minutes, line.Multiplier, line.Amount).Should().Be(("17:00", "19:00", 105, 1.2m, 7_000L));
        quote.Blocks!.Select(b => (b.Kind, b.Minutes, b.Price)).Should().Equal(("FirstBlock", 90, 30_000L), ("Hourly", 30, 10_000L));
        quote.Blocks![0].Start.Should().Be(c.EntryUtc);
    }

    /// <summary>The DTOs serialise to the camelCase names of the contract and no longer have dynamicMultiplier.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Dtos_Json_UsesContractNames()
    {
        var c = Get("1");
        GivenTerms(PricingTerms.Default with { PeakWindows = c.Windows });

        var quote = await QuoteHandler().Handle(new GetReservationQuoteQuery(_lotId, c.EntryUtc, c.ExitUtc), CancellationToken.None);
        var dto = await CreateHandler().Handle(CreateCommand(c.EntryUtc, c.ExitUtc), CancellationToken.None);

        using var q = JsonDocument.Parse(JsonSerializer.Serialize(quote, Web));
        foreach (var key in new[] { "baseAmount", "peakSurcharge", "overnightAmount", "peakMinutes", "overnightPeriods", "peakLines", "blocks", "totalAmount", "hourlyRate" })
        {
            q.RootElement.TryGetProperty(key, out _).Should().BeTrue(key);
        }

        q.RootElement.TryGetProperty("dynamicMultiplier", out _).Should().BeFalse();
        var line = q.RootElement.GetProperty("peakLines")[0];
        foreach (var key in new[] { "kind", "label", "start", "end", "scheduleStart", "scheduleEnd", "minutes", "multiplier", "amount" })
        {
            line.TryGetProperty(key, out _).Should().BeTrue(key);
        }

        line.GetProperty("start").GetString().Should().EndWith("Z");
        var block = q.RootElement.GetProperty("blocks")[0];
        foreach (var key in new[] { "kind", "start", "end", "minutes", "price" })
        {
            block.TryGetProperty(key, out _).Should().BeTrue(key);
        }

        using var r = JsonDocument.Parse(JsonSerializer.Serialize(dto, Web));
        r.RootElement.GetProperty("peakSurcharge").GetInt64().Should().Be(7_000);
        r.RootElement.GetProperty("peakMinutes").GetInt32().Should().Be(105);
        r.RootElement.TryGetProperty("dynamicMultiplier", out _).Should().BeFalse();
    }

    /// <summary>With no window in the stay the quote still has empty (not null) lines and some blocks.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Quote_WithoutPeak_HasEmptyLines()
    {
        var c = Get("4");
        GivenTerms(PricingTerms.Default with { PeakWindows = c.Windows });

        var quote = await QuoteHandler().Handle(new GetReservationQuoteQuery(_lotId, c.EntryUtc, c.ExitUtc), CancellationToken.None);

        quote.PeakLines.Should().NotBeNull().And.BeEmpty();
        quote.Blocks.Should().NotBeNullOrEmpty();
        quote.PeakSurcharge.Should().Be(0);
    }

    /// <summary>The quote asks Parking once and does not depend on the clock: a start already past gives the same price.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Quote_StartInThePast_IsPricedOnTheGivenTimes()
    {
        var c = Get("1");
        GivenTerms(PricingTerms.Default with { PeakWindows = c.Windows });
        // The quote handler takes no clock any more, so "now" cannot change the price
        var late = new GetReservationQuoteQueryHandler(_gateway.Object);

        var quote = await late.Handle(new GetReservationQuoteQuery(_lotId, c.EntryUtc, c.ExitUtc), CancellationToken.None);

        quote.TotalAmount.Should().Be(47_000);
        _gateway.Verify(g => g.GetLotPricingAsync(_lotId, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>A monthly pass keeps its flat price with no surcharge, even in a lot with windows.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Monthly_IsUnchanged()
    {
        var terms = PricingTerms.Default with { PeakWindows = [K1] };
        GivenTerms(terms);
        var start = Vn(23, 10, 0);

        var quote = await QuoteHandler().Handle(new GetReservationQuoteQuery(_lotId, start, start, "Monthly"), CancellationToken.None);
        await CreateHandler().Handle(CreateCommand(start, start, "Monthly"), CancellationToken.None);

        quote.TotalAmount.Should().Be(terms.MonthlyFee);
        quote.BaseAmount.Should().Be(terms.MonthlyFee);
        quote.PeakSurcharge.Should().Be(0);
        (quote.PeakLines ?? []).Should().BeEmpty();
        _saved!.BookingType.Should().Be(BookingType.Monthly);
        _saved.TotalAmount.Should().Be(terms.MonthlyFee);
        _saved.PeakSurchargeVnd.Should().Be(0);
        _saved.PeakMinutes.Should().Be(0);
    }

    /// <summary>Q7: a lot whose prices are all 0 is free for bookings too.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task FreeLot_IsFreeForBookings()
    {
        var c = Get("9");
        GivenTerms(PricingTerms.Default with
        {
            FirstBlockPrice = 0, HourlyPrice = 0, ExtendedBlockPrice = 0, OvernightFee = 0, PeakWindows = c.Windows
        });

        var quote = await QuoteHandler().Handle(new GetReservationQuoteQuery(_lotId, c.EntryUtc, c.ExitUtc), CancellationToken.None);
        await CreateHandler().Handle(CreateCommand(c.EntryUtc, c.ExitUtc), CancellationToken.None);

        quote.TotalAmount.Should().Be(0);
        _saved!.TotalAmount.Should().Be(0);
        _saved.PeakSurchargeVnd.Should().Be(0);
    }

    /// <summary>When Parking cannot be reached the gateway gives the default tariff without windows: no surcharge.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ParkingDown_DefaultTariffWithoutWindows()
    {
        GivenTerms(PricingTerms.Default);

        var quote = await QuoteHandler().Handle(new GetReservationQuoteQuery(_lotId, Vn(23, 17, 0), Vn(23, 19, 0)), CancellationToken.None);

        quote.TotalAmount.Should().Be(40_000);
        quote.PeakSurcharge.Should().Be(0);
        quote.PeakLines.Should().BeEmpty();
    }
}
