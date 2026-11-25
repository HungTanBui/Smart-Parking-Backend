using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Persistence.Context;
using SmartParking.Shared.Pricing;
using SmartParking.Booking.Tests.Pricing;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Session.Tests.Domain;

/// <summary>
/// Session side of the time-segmented peak pricing: the thin calculator over the shared one (grace on), the snapshot
/// stored on the session (NULL = old session, [] = no windows), the exit paths of the entity and the monthly pass.
/// </summary>
public class SessionSegmentedFeeTests
{
    /// <summary>
    /// Builds a snapshot with windows.
    /// </summary>
    /// <param name="windows">Windows; null keeps the old whole-stay rule.</param>
    /// <returns>The snapshot.</returns>
    private static SessionPricingSnapshot Snap(IReadOnlyList<PeakWindowSpec>? windows) =>
        SessionPricingSnapshot.Default with { PeakWindows = windows };

    /// <summary>
    /// Creates an active session with the snapshot.
    /// </summary>
    /// <param name="snapshot">Pricing snapshot.</param>
    /// <param name="entryUtc">Entry time.</param>
    /// <returns>The session.</returns>
    private static ParkingSession NewSession(SessionPricingSnapshot snapshot, DateTime entryUtc) =>
        ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A01", "51H-611.01", "sessions/x/entry.jpg", null, 95, true, snapshot,
            entryTimeUtc: entryUtc);

    /// <summary>Session column of the contract table, grace on.</summary>
    /// <param name="id">Row id.</param>
    [Theory]
    [MemberData(nameof(SegmentedPricingCases.SessionRowIds), MemberType = typeof(SegmentedPricingCases))]
    public void CalculateDetailed_MatchesContractTable(string id)
    {
        var c = Get(id);
        // Parking caps windows before sending; Session then trusts the stored values
        IReadOnlyList<PeakWindowSpec> windows = c.MaxMultiplier < 1.5m
            ? c.Windows.Select(w => new PeakWindowSpec(w.Start, w.End, w.Days, Math.Min(w.Multiplier, c.MaxMultiplier))).ToList()
            : c.Windows;
        var snapshot = Snap(windows) with
        {
            FirstBlockPriceVnd = c.Tariff.FirstBlockPrice, HourlyPriceVnd = c.Tariff.HourlyPrice,
            ExtendedBlockPriceVnd = c.Tariff.ExtendedBlockPrice, OvernightFeeVnd = c.Tariff.OvernightFee
        };

        var fee = SessionFeeCalculator.CalculateDetailed(c.EntryUtc, c.ExitUtc, snapshot);

        fee.FeeVnd.Should().Be(c.ExpectedTotal);
        fee.GraceApplied.Should().Be(c.ExpectedGrace);
        fee.BaseFeeVnd.Should().Be(c.ExpectedBase);
        fee.PeakSurchargeVnd.Should().Be(c.ExpectedSurcharge);
        fee.TimeFeeVnd.Should().Be(c.ExpectedBase + c.ExpectedSurcharge);
        fee.OvernightFeeVnd.Should().Be(c.ExpectedOvernightFee);
        fee.TotalMinutes.Should().Be(c.ExpectedRaw);
        fee.PeakMinutes.Should().Be(c.ExpectedLines.Where(l => l.Kind == PeakLineKind.Peak).Sum(l => l.Minutes));
        (fee.PeakLines ?? []).Select(l => l.Amount).Should().Equal(c.ExpectedLines.Select(l => l.Amount));
        SessionFeeCalculator.Calculate(c.EntryUtc, c.ExitUtc, snapshot).FeeVnd.Should().Be(c.ExpectedTotal);
    }

    /// <summary>The block counts of the old breakdown are derived from the shared blocks (26 hours, row 6).</summary>
    [Fact]
    public void CalculateDetailed_MapsBlocksToTheOldFields()
    {
        var c = Get("6");

        var fee = SessionFeeCalculator.CalculateDetailed(c.EntryUtc, c.ExitUtc, Snap([K1, K2]));

        fee.FirstBlockFeeVnd.Should().Be(30_000);
        fee.ExtraHours.Should().Be(23);
        fee.HourlyFeeVnd.Should().Be(230_000);
        fee.ExtendedBlocks.Should().Be(1);
        fee.ExtendedFeeVnd.Should().Be(75_000);
        fee.BaseFeeVnd.Should().Be(335_000);
        fee.TimeFeeVnd.Should().Be(361_000);
        fee.OvernightPeriods.Should().Be(1);
        fee.OvernightFeeVnd.Should().Be(50_000);
        fee.BilledMinutes.Should().Be(1560);
        fee.FormattedDuration.Should().Be("26h 00m");
        fee.Blocks.Should().HaveCount(25);
    }

    /// <summary>An exit that is not after the entry keeps the old "free, 1 minute" result.</summary>
    [Fact]
    public void CalculateDetailed_ExitNotAfterEntry_IsFreeOneMinute()
    {
        var entry = Vn(23, 17, 0);

        var fee = SessionFeeCalculator.CalculateDetailed(entry, entry.AddMinutes(-5), Snap([K1]));

        (fee.TotalMinutes, fee.FormattedDuration, fee.FeeVnd, fee.GraceApplied).Should().Be((1, "00h 01m", 0L, true));
    }

    /// <summary>NULL windows keep the old rule: the multiplier decided at entry scales the whole stay.</summary>
    [Fact]
    public void OldSession_NullWindows_KeepsWholeStayMultiplier()
    {
        var old = SessionPricingSnapshot.Default with { DynamicMultiplier = 1.2m };

        var fee = SessionFeeCalculator.CalculateDetailed(Vn(23, 16, 45), Vn(23, 18, 45), old);

        fee.FeeVnd.Should().Be(48_000);
        fee.PeakSurchargeVnd.Should().Be(8_000);
        (fee.PeakLines ?? []).Should().BeEmpty();
    }

    /// <summary>An empty list means "no windows": the old multiplier is not applied.</summary>
    [Fact]
    public void EmptyWindows_DoNotApplyTheOldMultiplier()
    {
        var snapshot = Snap([]) with { DynamicMultiplier = 1.3m };

        var fee = SessionFeeCalculator.CalculateDetailed(Vn(23, 16, 45), Vn(23, 18, 45), snapshot);

        fee.FeeVnd.Should().Be(40_000);
        fee.PeakSurchargeVnd.Should().Be(0);
    }

    /// <summary>The entity stores NULL for an old Parking, [] for no windows and JSON for a schedule.</summary>
    [Fact]
    public void CreateCheckIn_StoresTheSnapshotColumns()
    {
        var entry = Vn(23, 16, 45);

        var old = NewSession(SessionPricingSnapshot.Default, entry);
        var none = NewSession(Snap([]), entry);
        var with = NewSession(Snap([K1]), entry);

        old.PeakWindowsJson.Should().BeNull();
        old.GetPricingSnapshot().PeakWindows.Should().BeNull();
        none.PeakWindowsJson.Should().Be("[]");
        none.GetPricingSnapshot().PeakWindows.Should().NotBeNull().And.BeEmpty();
        with.PeakWindowsJson.Should().Be(PeakWindowJson.Serialize([K1]));
        var back = with.GetPricingSnapshot();
        back.PeakWindows!.Single().IsoDays.Should().Equal(1, 2, 3, 4, 5);
        back.PeakWindows!.Single().Multiplier.Should().Be(1.2m);
    }

    /// <summary>Unreadable stored JSON reads as no windows.</summary>
    [Fact]
    public void GetPricingSnapshot_CorruptJson_ReadsAsEmpty()
    {
        var session = NewSession(Snap([K1]), Vn(23, 17, 0));
        typeof(ParkingSession).GetProperty(nameof(ParkingSession.PeakWindowsJson))!.SetValue(session, "{not json");

        session.GetPricingSnapshot().PeakWindows.Should().NotBeNull().And.BeEmpty();
    }

    /// <summary>Team decision 25/11: only peak minutes are surcharged; every line is a peak line.</summary>
    [Fact]
    public void CalculateFeeAt_OnlyPeakLines()
    {
        var entry = Vn(23, 17, 0);
        var session = NewSession(Snap([K1]), entry);

        var detail = session.CalculateFeeAt(Vn(23, 19, 0));

        detail.FeeVnd.Should().Be(48_000);
        detail.TotalMinutes.Should().Be(120);
        detail.PeakLines!.Should().OnlyContain(l => l.Kind == PeakLineKind.Peak);
    }

    /// <summary>Check-out records the surcharge of the time fee and the segmented total; unset before exit.</summary>
    [Fact]
    public void CompleteCheckOut_RecordsPeakSurcharge()
    {
        var session = NewSession(Snap([K1]), Vn(23, 16, 45));
        session.PeakSurchargeVnd.Should().BeNull();

        session.CompleteCheckOut("51H-611.01", null, null, 95, exitTimeUtc: Vn(23, 18, 45));

        session.PeakSurchargeVnd.Should().Be(7_000);
        session.TotalFeeVnd.Should().Be(47_000);
    }

    /// <summary>A fee override changes the total but the stored surcharge stays the computed one.</summary>
    [Fact]
    public void CompleteCheckOut_WithOverride_KeepsComputedSurcharge()
    {
        var session = NewSession(Snap([K1]), Vn(23, 16, 45));

        session.CompleteCheckOut("51H-611.01", null, null, 95, exitTimeUtc: Vn(23, 18, 45), overriddenFeeVnd: 10_000);

        session.PeakSurchargeVnd.Should().Be(7_000);
        session.TotalFeeVnd.Should().Be(10_000);
    }

    /// <summary>An old session records the surcharge of the whole-stay rule.</summary>
    [Fact]
    public void CompleteCheckOut_OldSession_RecordsWholeStaySurcharge()
    {
        var session = NewSession(SessionPricingSnapshot.Default with { DynamicMultiplier = 1.2m }, Vn(23, 17, 0));

        session.CompleteCheckOut("51H-611.01", null, null, 95, exitTimeUtc: Vn(23, 19, 0));

        session.PeakSurchargeVnd.Should().Be(8_000);
        session.TotalFeeVnd.Should().Be(48_000);
    }

    /// <summary>Monthly pass ending mid-stay: only the time after it ends is charged, by segments (contract: 48.000).</summary>
    [Fact]
    public void MonthlyPassFee_ExpiringMidStay_ChargesTheRestBySegments()
    {
        var pass = new PrepaidBookingInfo(Guid.NewGuid(), "MP-1", 0, BookingType: "Monthly", EndTimeUtc: Vn(23, 17, 0));

        var owed = MonthlyPassFee.Owed(Vn(23, 15, 0), Vn(23, 18, 45), pass, Snap([K1]));
        var stillValid = MonthlyPassFee.Owed(Vn(23, 15, 0), Vn(23, 16, 45), pass, Snap([K1]));

        owed.Should().Be(48_000);
        stillValid.Should().Be(0);
    }

    /// <summary>The peak snapshot columns are nullable without a default (DB review 20/11); the occupancy column is gone (25/11).</summary>
    [Fact]
    public void Model_HasNullablePeakSnapshotColumns()
    {
        var options = new DbContextOptionsBuilder<SessionDbContext>().UseSqlServer("Server=unused;Database=unused").Options;
        using var context = new SessionDbContext(options);
        var entity = context.Model.FindEntityType(typeof(ParkingSession))!;

        foreach (var name in new[] { nameof(ParkingSession.PeakWindowsJson), nameof(ParkingSession.PeakSurchargeVnd) })
        {
            var p = entity.FindProperty(name)!;
            p.IsNullable.Should().BeTrue(name);
            p.GetDefaultValue().Should().BeNull(name);
        }

        entity.FindProperty("OccupancyMultiplier").Should().BeNull();
    }
}
