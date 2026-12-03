using FluentAssertions;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Domain;

/// <summary>
/// Unit tests for overstay and wrong-slot penalty surcharge calculation on <see cref="ParkingSession"/>.
/// </summary>
public class PenaltyFeeCalculationTests
{
    private static readonly SessionPricingSnapshot FlatDayPricing = SessionPricingSnapshot.Default with
    {
        OvernightFeeVnd = 0
    };

    private static ParkingSession CreateBookedSession(DateTime entryUtc, DateTime? bookedEndUtc) =>
        ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "A-01",
            entryLicensePlate: "51K-882.99",
            entryFullImagePath: "entry.jpg",
            entryCroppedPlatePath: null,
            entryConfidence: 96.0,
            entryAutoAccepted: true,
            pricing: FlatDayPricing,
            entryTimeUtc: entryUtc,
            reservationId: bookedEndUtc.HasValue ? Guid.NewGuid() : null,
            bookedEndTimeUtc: bookedEndUtc);

    [Fact]
    public void CalculateFeeAt_WhenExitAtOrBeforeBookedEnd_HasNoPenaltySurcharge()
    {
        var entryUtc = FixedTimeProvider.DaytimeUtc;
        var bookedEndUtc = entryUtc.AddHours(2);
        var session = CreateBookedSession(entryUtc, bookedEndUtc);

        var atBookedEnd = session.CalculateFeeAt(bookedEndUtc);
        var beforeBookedEnd = session.CalculateFeeAt(bookedEndUtc.AddMinutes(-15));

        atBookedEnd.PenaltySurchargeVnd.Should().Be(0);
        atBookedEnd.PenaltyStartUtc.Should().BeNull();
        atBookedEnd.FeeVnd.Should().Be(SessionFeeCalculator.CalculateDetailed(entryUtc, bookedEndUtc, FlatDayPricing).FeeVnd);

        beforeBookedEnd.PenaltySurchargeVnd.Should().Be(0);
        beforeBookedEnd.PenaltyStartUtc.Should().BeNull();
    }

    [Fact]
    public void CalculateFeeAt_WhenOverstay_DoublesOverstayPeriodFee()
    {
        var entryUtc = FixedTimeProvider.DaytimeUtc;
        var bookedEndUtc = entryUtc.AddMinutes(90); // 30,000 VND
        var exitUtc = entryUtc.AddMinutes(150);     // 40,000 VND normal
        var session = CreateBookedSession(entryUtc, bookedEndUtc);

        var feeToBookedEnd = SessionFeeCalculator.CalculateDetailed(entryUtc, bookedEndUtc, FlatDayPricing).FeeVnd;
        var feeToExit = SessionFeeCalculator.CalculateDetailed(entryUtc, exitUtc, FlatDayPricing).FeeVnd;
        var expectedSurcharge = feeToExit - feeToBookedEnd;

        var breakdown = session.CalculateFeeAt(exitUtc);

        breakdown.PenaltyStartUtc.Should().Be(bookedEndUtc);
        breakdown.PenaltySurchargeVnd.Should().Be(expectedSurcharge);
        breakdown.FeeVnd.Should().Be(feeToExit + expectedSurcharge);
    }

    [Fact]
    public void CalculateFeeAt_WhenWrongSlotReported_DoublesFeeFromReportedTime()
    {
        var entryUtc = FixedTimeProvider.DaytimeUtc;
        var reportedUtc = entryUtc.AddMinutes(90);
        var exitUtc = entryUtc.AddMinutes(210);
        var session = CreateBookedSession(entryUtc, bookedEndUtc: null);
        session.MarkWrongSlotReported(reportedUtc);

        var feeBeforeReport = SessionFeeCalculator.CalculateDetailed(entryUtc, reportedUtc, FlatDayPricing).FeeVnd;
        var feeToExit = SessionFeeCalculator.CalculateDetailed(entryUtc, exitUtc, FlatDayPricing).FeeVnd;
        var expectedSurcharge = feeToExit - feeBeforeReport;

        var breakdown = session.CalculateFeeAt(exitUtc);

        breakdown.PenaltyStartUtc.Should().Be(reportedUtc);
        breakdown.PenaltySurchargeVnd.Should().Be(expectedSurcharge);
        breakdown.FeeVnd.Should().Be(feeToExit + expectedSurcharge);
    }

    [Theory]
    [InlineData(60, 120, 60)]
    [InlineData(120, 60, 60)]
    public void CalculateFeeAt_WhenBothOverstayAndWrongSlot_UsesEarliestStartTime(
        int bookedEndOffsetMinutes,
        int wrongSlotOffsetMinutes,
        int expectedEarliestOffsetMinutes)
    {
        var entryUtc = FixedTimeProvider.DaytimeUtc;
        var bookedEndUtc = entryUtc.AddMinutes(bookedEndOffsetMinutes);
        var wrongSlotUtc = entryUtc.AddMinutes(wrongSlotOffsetMinutes);
        var exitUtc = entryUtc.AddMinutes(240);
        var expectedStartUtc = entryUtc.AddMinutes(expectedEarliestOffsetMinutes);

        var session = CreateBookedSession(entryUtc, bookedEndUtc);
        session.MarkWrongSlotReported(wrongSlotUtc);

        var feeBeforePenalty = SessionFeeCalculator.CalculateDetailed(entryUtc, expectedStartUtc, FlatDayPricing).FeeVnd;
        var feeToExit = SessionFeeCalculator.CalculateDetailed(entryUtc, exitUtc, FlatDayPricing).FeeVnd;
        var expectedSurcharge = feeToExit - feeBeforePenalty;

        var breakdown = session.CalculateFeeAt(exitUtc);

        breakdown.PenaltyStartUtc.Should().Be(expectedStartUtc);
        breakdown.PenaltySurchargeVnd.Should().Be(expectedSurcharge);
        breakdown.FeeVnd.Should().Be(feeToExit + expectedSurcharge);
    }

    [Fact]
    public void CalculateFeeAt_WhenWrongSlotCancelled_HasNoPenaltySurcharge()
    {
        var entryUtc = FixedTimeProvider.DaytimeUtc;
        var exitUtc = entryUtc.AddMinutes(180);
        var session = CreateBookedSession(entryUtc, bookedEndUtc: null);

        session.MarkWrongSlotReported(entryUtc.AddMinutes(30));
        session.ClearWrongSlotReported();

        var normalBreakdown = SessionFeeCalculator.CalculateDetailed(entryUtc, exitUtc, FlatDayPricing);
        var breakdown = session.CalculateFeeAt(exitUtc);

        breakdown.PenaltyStartUtc.Should().BeNull();
        breakdown.PenaltySurchargeVnd.Should().Be(0);
        breakdown.FeeVnd.Should().Be(normalBreakdown.FeeVnd);
    }
}
