using FluentAssertions;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests;

public class ParkingSessionDomainTests
{
    [Fact]
    public void LicensePlateNormalizer_ShouldNormalizeAndFormatVietnamesePlates()
    {
        LicensePlateNormalizer.Normalize("51k-882.99").Should().Be("51K88299");
        LicensePlateNormalizer.FormatDisplay("51k88299").Should().Be("51K-882.99");
    }

    [Fact]
    public void SessionFeeCalculator_ShouldRespectGraceAndFirstBlockTariff()
    {
        var pricing = SessionPricingSnapshot.Default;
        var entry = new DateTime(2026, 10, 23, 8, 0, 0, DateTimeKind.Utc);

        var withinGrace = SessionFeeCalculator.Calculate(entry, entry.AddMinutes(10), pricing);
        withinGrace.FeeVnd.Should().Be(0);

        var firstBlock = SessionFeeCalculator.Calculate(entry, entry.AddMinutes(80), pricing);
        firstBlock.FeeVnd.Should().Be(30_000);

        var twoHours = SessionFeeCalculator.Calculate(entry, entry.AddMinutes(130), pricing);
        twoHours.FeeVnd.Should().Be(40_000);
    }

    [Fact]
    public void ParkingSession_CreateCheckInAndCompleteCheckOut_ShouldSetStatusAndPlateMatch()
    {
        var id = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var entryTime = DateTime.UtcNow.AddMinutes(-100);

        var session = ParkingSession.CreateCheckIn(
            id: id,
            parkingLotId: lotId,
            slotId: slotId,
            slotCode: "g-a05",
            entryLicensePlate: "51K-882.99",
            entryFullImagePath: "sessions/test/entry-full.jpg",
            entryCroppedPlatePath: "sessions/test/entry-plate.jpg",
            entryConfidence: 96.5,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: entryTime);

        session.Status.Should().Be(ParkingSessionStatus.Active);
        session.NormalizedEntryPlate.Should().Be("51K88299");
        session.SlotCode.Should().Be("G-A05");

        session.CompleteCheckOut(
            exitLicensePlate: "51K88299",
            exitFullImagePath: "sessions/test/exit-full.jpg",
            exitCroppedPlatePath: "sessions/test/exit-plate.jpg",
            exitConfidence: 95.0,
            exitTimeUtc: entryTime.AddMinutes(100));

        session.Status.Should().Be(ParkingSessionStatus.Completed);
        session.IsPlateMatched.Should().BeTrue();
        session.TotalFeeVnd.Should().Be(40_000);
    }
}
