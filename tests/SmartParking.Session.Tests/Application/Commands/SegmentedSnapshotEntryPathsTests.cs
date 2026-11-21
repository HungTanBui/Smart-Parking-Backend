using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Pricing;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Every way a session is created must store the peak snapshot Parking returned at OccupySlot: staff check-in
/// (walk-in and booked slot) and the gate auto-session of RecognizeVehicle (automatic LPR and with a staff id).
/// NULL from an older Parking stays NULL.
/// </summary>
public class SegmentedSnapshotEntryPathsTests
{
    private readonly Guid _lotId = Guid.NewGuid();
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly Mock<IParkingSessionRepository> _repo = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<ISessionImageStorage> _images = new();
    private readonly Mock<IParkingLotGrpcGateway> _lot = new();
    private ParkingSession? _saved;

    /// <summary>
    /// Captures the saved session.
    /// </summary>
    public SegmentedSnapshotEntryPathsTests()
    {
        _repo.Setup(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()))
            .Callback<ParkingSession, CancellationToken>((s, _) => _saved = s)
            .Returns(Task.CompletedTask);
        _uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _images.Setup(s => s.UploadAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("sessions/x/img.jpg");
    }

    /// <summary>
    /// Makes OccupySlot succeed with the pricing snapshot.
    /// </summary>
    /// <param name="slotCode">Slot code.</param>
    /// <param name="pricing">Snapshot returned by Parking.</param>
    private void GivenOccupy(string slotCode, SessionPricingSnapshot pricing) =>
        _lot.Setup(g => g.OccupySlotAsync(It.IsAny<Guid?>(), slotCode, It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "OK", _slotId, slotCode, _lotId, pricing));

    /// <summary>
    /// Runs a staff check-in.
    /// </summary>
    /// <returns>The completed task.</returns>
    private Task StaffCheckInAsync()
    {
        var handler = new ConfirmCheckInCommandHandler(
            _repo.Object, _uow.Object, _images.Object, _lot.Object, new Mock<IVehicleGrpcGateway>().Object,
            new Mock<INotificationSender>().Object, NullLogger<ConfirmCheckInCommandHandler>.Instance);
        return handler.Handle(new ConfirmCheckInCommand(
            "51K-882.99", "G-A01", 96.0, true, [0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg", null, "SUV", _lotId, Guid.NewGuid(), "Staff"),
            CancellationToken.None);
    }

    /// <summary>
    /// Runs the gate recognition in check-in mode for an unbooked car.
    /// </summary>
    /// <param name="staffId">Staff id, or null for the automatic gate (customer self-service).</param>
    /// <returns>The completed task.</returns>
    private async Task GateCheckInAsync(Guid? staffId)
    {
        var vision = new Mock<IVisionPlateRecognizer>();
        vision.Setup(v => v.RecognizePlateAsync(It.IsAny<byte[]>(), "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "OK"));
        _lot.Setup(p => p.CheckSlotAvailabilityAsync(_lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(true, _slotId, "G-A01", 1, _lotId, SessionPricingSnapshot.Default));
        var lookup = new Mock<IPrepaidBookingLookup>();
        lookup.Setup(b => b.FindAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PrepaidBookingInfo?)null);
        var barrier = new Mock<IBarrierGateway>();
        barrier.Setup(b => b.OpenEntryBarrierAsync(It.IsAny<BarrierOpenCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BarrierOpenResult(true, "OK"));
        var handler = new RecognizeVehicleCommandHandler(
            vision.Object, _repo.Object, _lot.Object, _images.Object, lookup.Object, barrier.Object,
            new Mock<INotificationSender>().Object, _uow.Object, new Mock<IVehicleGrpcGateway>().Object);

        await handler.Handle(new RecognizeVehicleCommand([0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg", "checkin", _lotId, staffId), CancellationToken.None);
    }

    /// <summary>Staff check-in stores the windows and the nearly-full multiplier from Parking.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ConfirmCheckIn_StoresPeakSnapshot()
    {
        GivenOccupy("G-A01", SessionPricingSnapshot.Default with { PeakWindows = [K1, K2], OccupancyMultiplier = 1.3m, DynamicMultiplier = 1.3m });

        await StaffCheckInAsync();

        _saved.Should().NotBeNull();
        _saved!.PeakWindowsJson.Should().Be(PeakWindowJson.Serialize([K1, K2]));
        _saved.OccupancyMultiplier.Should().Be(1.3m);
        _saved.DynamicMultiplier.Should().Be(1.3m);
    }

    /// <summary>A booked slot is checked in with occupancy 1.0 but still gets the schedule.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ConfirmCheckIn_BookedSlot_StoresWindowsWithOccupancyOne()
    {
        GivenOccupy("G-A01", SessionPricingSnapshot.Default with { PeakWindows = [K1], OccupancyMultiplier = 1.0m, DynamicMultiplier = 1.0m });

        await StaffCheckInAsync();

        _saved!.PeakWindowsJson.Should().Be(PeakWindowJson.Serialize([K1]));
        _saved.OccupancyMultiplier.Should().Be(1.0m);
    }

    /// <summary>A lot without windows is stored as [] (not NULL).</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ConfirmCheckIn_NoWindows_StoresEmptyArray()
    {
        GivenOccupy("G-A01", SessionPricingSnapshot.Default with { PeakWindows = [], OccupancyMultiplier = 1.0m });

        await StaffCheckInAsync();

        _saved!.PeakWindowsJson.Should().Be("[]");
    }

    /// <summary>An older Parking (NULL snapshot) leaves the columns NULL so the old rule keeps billing.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ConfirmCheckIn_OlderParking_StoresNull()
    {
        GivenOccupy("G-A01", SessionPricingSnapshot.Default with { DynamicMultiplier = 1.2m });

        await StaffCheckInAsync();

        _saved!.PeakWindowsJson.Should().BeNull();
        _saved.OccupancyMultiplier.Should().BeNull();
        _saved.DynamicMultiplier.Should().Be(1.2m);
    }

    /// <summary>The gate creates a customer self-service session (no staff) with the snapshot.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task RecognizeVehicle_CustomerSelfCreated_StoresPeakSnapshot()
    {
        GivenOccupy("G-A01", SessionPricingSnapshot.Default with { PeakWindows = [K1], OccupancyMultiplier = 1.0m });

        await GateCheckInAsync(staffId: null);

        _saved.Should().NotBeNull();
        _saved!.CheckInStaffId.Should().BeNull();
        _saved.PeakWindowsJson.Should().Be(PeakWindowJson.Serialize([K1]));
        _saved.OccupancyMultiplier.Should().Be(1.0m);
    }

    /// <summary>The gate session created with a staff id stores it too, and NULL stays NULL.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task RecognizeVehicle_WithStaff_StoresPeakSnapshot()
    {
        GivenOccupy("G-A01", SessionPricingSnapshot.Default with { PeakWindows = [K2], OccupancyMultiplier = 1.3m });

        await GateCheckInAsync(staffId: Guid.NewGuid());

        _saved!.CheckInStaffId.Should().NotBeNull();
        _saved.PeakWindowsJson.Should().Be(PeakWindowJson.Serialize([K2]));
        _saved.OccupancyMultiplier.Should().Be(1.3m);
    }

    /// <summary>At the gate an older Parking leaves the columns NULL.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task RecognizeVehicle_OlderParking_StoresNull()
    {
        GivenOccupy("G-A01", SessionPricingSnapshot.Default);

        await GateCheckInAsync(staffId: null);

        _saved!.PeakWindowsJson.Should().BeNull();
        _saved.OccupancyMultiplier.Should().BeNull();
    }
}
