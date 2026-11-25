using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Persistence.Context;

namespace SmartParking.Booking.Tests.Domain;

/// <summary>
/// The reservation stores the peak surcharge and peak minutes included in its total; the old multiplier is gone.
/// </summary>
public class ReservationPeakSurchargeEntityTests
{
    /// <summary>
    /// Creates a pending reservation.
    /// </summary>
    /// <param name="total">Total amount.</param>
    /// <param name="surcharge">Peak surcharge.</param>
    /// <param name="minutes">Peak minutes.</param>
    /// <returns>The reservation.</returns>
    private static Reservation Create(long total, long surcharge, int minutes)
    {
        var start = new DateTime(2026, 11, 23, 10, 0, 0, DateTimeKind.Utc);
        return Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(), "51F-12345", "car4",
            start, start.AddHours(2), total, peakSurchargeVnd: surcharge, peakMinutes: minutes);
    }

    /// <summary>The surcharge and minutes are stored; defaults are 0.</summary>
    [Fact]
    public void CreatePending_StoresSurchargeAndMinutes()
    {
        var r = Create(48_000, 8_000, 120);
        var start = new DateTime(2026, 11, 23, 10, 0, 0, DateTimeKind.Utc);
        var plain = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(), "51F-12345", "car4", start, start.AddHours(2), 40_000);

        r.PeakSurchargeVnd.Should().Be(8_000L);
        r.PeakMinutes.Should().Be(120);
        // Every new booking stores a value (0 when no peak), so it is recognised as segmented-priced
        plain.PeakSurchargeVnd.Should().Be(0L);
        plain.PeakMinutes.Should().Be(0);
        plain.IsSegmentedPriced.Should().BeTrue();
    }

    /// <summary>The surcharge may equal the total but not exceed it; nothing may be negative.</summary>
    /// <param name="total">Total.</param>
    /// <param name="surcharge">Surcharge.</param>
    /// <param name="minutes">Minutes.</param>
    /// <param name="valid">Whether creation is allowed.</param>
    [Theory]
    [InlineData(48_000, 48_000, 10, true)]
    [InlineData(48_000, 48_001, 10, false)]
    [InlineData(48_000, -1, 10, false)]
    [InlineData(48_000, 0, -1, false)]
    public void CreatePending_ValidatesSurchargeAndMinutes(long total, long surcharge, int minutes, bool valid)
    {
        var act = () => Create(total, surcharge, minutes);

        if (valid)
        {
            act.Should().NotThrow();
        }
        else
        {
            act.Should().Throw<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>The start-time multiplier members of the old rule are removed.</summary>
    [Fact]
    public void OldMultiplierMembers_AreGone()
    {
        typeof(Reservation).GetMember("DynamicMultiplier").Should().BeEmpty();
        typeof(Reservation).GetMember("MaxDynamicMultiplier").Should().BeEmpty();
        typeof(IParkingSlotGateway).GetMethods().Where(m => m.Name == "GetLotPricingAsync").Should().ContainSingle()
            .Which.GetParameters().Select(p => p.ParameterType).Should().Equal(typeof(Guid), typeof(CancellationToken));
    }

    /// <summary>The DTO maps the surcharge and minutes from the entity.</summary>
    [Fact]
    public void ReservationDto_MapsSurchargeAndMinutes()
    {
        var dto = SmartParking.Booking.Application.DTOs.ReservationDto.FromEntity(Create(48_000, 8_000, 120));

        (dto.PeakSurcharge, dto.PeakMinutes).Should().Be((8_000L, 120));
    }

    /// <summary>
    /// The columns are NULL without a default (NULL = booked before segmented pricing, decision H2 20/11) and the old
    /// column is no longer mapped.
    /// </summary>
    [Fact]
    public void Model_HasNullablePeakColumnsWithoutDefault()
    {
        var options = new DbContextOptionsBuilder<BookingDbContext>().UseSqlServer("Server=unused;Database=unused").Options;
        using var context = new BookingDbContext(options);
        var entity = context.Model.FindEntityType(typeof(Reservation))!;

        var surcharge = entity.FindProperty(nameof(Reservation.PeakSurchargeVnd))!;
        var minutes = entity.FindProperty(nameof(Reservation.PeakMinutes))!;

        surcharge.IsNullable.Should().BeTrue();
        surcharge.GetDefaultValue().Should().BeNull();
        minutes.IsNullable.Should().BeTrue();
        minutes.GetDefaultValue().Should().BeNull();
        entity.FindProperty(nameof(Reservation.IsSegmentedPriced)).Should().BeNull();
        entity.FindProperty("DynamicMultiplier").Should().BeNull();
    }
}
