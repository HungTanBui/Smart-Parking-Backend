using FluentAssertions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Unit tests for US-5.5: Handling guest vehicles (Khách vãng lai) by automatically creating
/// temporary active parking sessions upon high-confidence recognition and barrier auto-opening.
/// </summary>
public class GuestVehicleAutoSessionTests
{
    private readonly Mock<IVisionPlateRecognizer> _visionMock = new();
    private readonly Mock<IParkingSessionRepository> _sessionRepoMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLotMock = new();
    private readonly Mock<ISessionImageStorage> _imageStorageMock = new();
    private readonly Mock<IPrepaidBookingLookup> _bookingLookupMock = new();
    private readonly Mock<IBarrierGateway> _barrierGatewayMock = new();
    private readonly Mock<INotificationSender> _notificationSenderMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IVehicleGrpcGateway> _vehicleGatewayMock = new();

    private RecognizeVehicleCommandHandler CreateHandler(bool withUnitOfWork = true) => new(
        _visionMock.Object,
        _sessionRepoMock.Object,
        _parkingLotMock.Object,
        _imageStorageMock.Object,
        _bookingLookupMock.Object,
        _barrierGatewayMock.Object,
        _notificationSenderMock.Object,
        withUnitOfWork ? _unitOfWorkMock.Object : null,
        _vehicleGatewayMock.Object);

    [Fact]
    public async Task Handle_GuestVehicleHighConfidence_AutoCreatesSessionAndOccupiesSlot()
    {
        // Arrange: Guest vehicle (no booking), confidence 96.5% (> 90%), available slot G-A01
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };

        _visionMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "OK"));

        _parkingLotMock
            .Setup(p => p.CheckSlotAvailabilityAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(true, slotId, "G-A01", 1, lotId, SessionPricingSnapshot.Default));

        _sessionRepoMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        _bookingLookupMock
            .Setup(b => b.FindAsync("51K-882.99", lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PrepaidBookingInfo?)null);

        _barrierGatewayMock
            .Setup(b => b.OpenEntryBarrierAsync(It.IsAny<BarrierOpenCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BarrierOpenResult(true, "Đã mở barrier"));

        _parkingLotMock
            .Setup(p => p.OccupySlotAsync(lotId, "G-A01", "51K-882.99", It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "OK", slotId, "G-A01", lotId, SessionPricingSnapshot.Default));

        _imageStorageMock
            .Setup(s => s.UploadAsync(It.IsAny<Guid>(), "entry-full", imageBytes, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("storage/sessions/entry-full.jpg");

        ParkingSession? savedSession = null;
        _sessionRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()))
            .Callback<ParkingSession, CancellationToken>((s, _) => savedSession = s)
            .Returns(Task.CompletedTask);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        // Act
        var result = await CreateHandler().Handle(
            new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", lotId, staffId),
            CancellationToken.None);

        // Assert
        result.Status.Should().Be("valid");
        result.BarrierOpened.Should().BeTrue();
        result.BarrierTrigger.Should().Be(nameof(BarrierTriggerReason.HighConfidence));
        result.SessionId.Should().NotBeNull();
        result.AssignedSlot.Should().Be("G-A01");
        result.BarrierMessage.Should().Contain("G-A01");

        _parkingLotMock.Verify(p => p.OccupySlotAsync(
            lotId, "G-A01", "51K-882.99", result.SessionId!.Value, It.IsAny<CancellationToken>()), Times.Once);

        _sessionRepoMock.Verify(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        savedSession.Should().NotBeNull();
        savedSession!.EntryLicensePlate.Should().Be("51K-882.99");
        savedSession.NormalizedEntryPlate.Should().Be("51K88299");
        savedSession.SlotCode.Should().Be("G-A01");
        savedSession.Status.Should().Be(ParkingSessionStatus.Active);
        savedSession.ReservationId.Should().BeNull("guest walk-in vehicles have no prepaid booking");

        _notificationSenderMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m =>
                m.UserId == staffId &&
                m.Title.Contains("phiên đỗ xe vãng lai") &&
                m.Body.Contains("51K-882.99")),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_GuestVehicleWhenLotFull_DoesNotOpenBarrierAndDoesNotCreateSession()
    {
        // Arrange: Lot is at 100% capacity for walk-in vehicles
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };

        _visionMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "OK"));

        _parkingLotMock
            .Setup(p => p.CheckSlotAvailabilityAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(false, Guid.Empty, string.Empty, 0, lotId, SessionPricingSnapshot.Default));

        _sessionRepoMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        _bookingLookupMock
            .Setup(b => b.FindAsync("51K-882.99", lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PrepaidBookingInfo?)null);

        // Act
        var result = await CreateHandler().Handle(
            new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", lotId, staffId),
            CancellationToken.None);

        // Assert: Barrier should NOT open, lot full message shown
        result.BarrierOpened.Should().BeNull();
        result.Status.Should().Be("needs_review");
        result.ErrorMessage.Should().Contain("đầy");
        result.SessionId.Should().BeNull();

        _barrierGatewayMock.Verify(b => b.OpenEntryBarrierAsync(It.IsAny<BarrierOpenCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _parkingLotMock.Verify(p => p.OccupySlotAsync(It.IsAny<Guid?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _sessionRepoMock.Verify(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GuestVehicleWhenOccupySlotFails_DoesNotPersistSession()
    {
        // Arrange: High confidence, but OccupySlotAsync fails in Parking service
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };

        _visionMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                true, "51K-882.99", true, 95.0, "Car", "Sedan", null, null, "OK"));

        _parkingLotMock
            .Setup(p => p.CheckSlotAvailabilityAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(true, slotId, "G-A01", 1, lotId, SessionPricingSnapshot.Default));

        _sessionRepoMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        _bookingLookupMock
            .Setup(b => b.FindAsync("51K-882.99", lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PrepaidBookingInfo?)null);

        _barrierGatewayMock
            .Setup(b => b.OpenEntryBarrierAsync(It.IsAny<BarrierOpenCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BarrierOpenResult(true, "Đã mở barrier"));

        _parkingLotMock
            .Setup(p => p.OccupySlotAsync(lotId, "G-A01", "51K-882.99", It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(false, "Slot occupied by another vehicle", Guid.Empty, "G-A01", lotId, SessionPricingSnapshot.Default));

        // Act
        var result = await CreateHandler().Handle(
            new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", lotId, staffId),
            CancellationToken.None);

        // Assert: Barrier opened per US-5.2, but session was not saved because slot failed
        result.BarrierOpened.Should().BeTrue();
        result.SessionId.Should().BeNull();
        _sessionRepoMock.Verify(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GuestVehicleRegisteredOwner_LinksOwnerAndSendsCheckedInNotice()
    {
        // Arrange: Guest vehicle without booking, but registered in Vehicle Service
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };

        _visionMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                true, "51K-882.99", true, 97.0, "Car", "Sedan", null, null, "OK"));

        _parkingLotMock
            .Setup(p => p.CheckSlotAvailabilityAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(true, slotId, "G-A02", 1, lotId, SessionPricingSnapshot.Default));

        _sessionRepoMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        _bookingLookupMock
            .Setup(b => b.FindAsync("51K-882.99", lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PrepaidBookingInfo?)null);

        _barrierGatewayMock
            .Setup(b => b.OpenEntryBarrierAsync(It.IsAny<BarrierOpenCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BarrierOpenResult(true, "Đã mở barrier"));

        _parkingLotMock
            .Setup(p => p.OccupySlotAsync(lotId, "G-A02", "51K-882.99", It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "OK", slotId, "G-A02", lotId, SessionPricingSnapshot.Default));

        _vehicleGatewayMock
            .Setup(v => v.GetVehicleByPlateAsync("51K-882.99", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RegisteredVehicleInfo("VEH-12345", ownerId, "51K-882.99", "Car"));

        ParkingSession? savedSession = null;
        _sessionRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()))
            .Callback<ParkingSession, CancellationToken>((s, _) => savedSession = s)
            .Returns(Task.CompletedTask);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        // Act
        var result = await CreateHandler().Handle(
            new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", lotId, staffId),
            CancellationToken.None);

        // Assert
        result.Status.Should().Be("valid");
        savedSession.Should().NotBeNull();
        savedSession!.OwnerUserId.Should().Be(ownerId);
        savedSession.RegisteredVehicleId.Should().Be("VEH-12345");

        // Verify owner received checked-in notification
        _notificationSenderMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m =>
                m.UserId == ownerId &&
                m.Title.Contains("đã vào bãi")),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(95.0, false, false, false, false, BarrierTriggerReason.None)] // No booking, lot full -> closed
    [InlineData(95.0, false, false, true, true, BarrierTriggerReason.HighConfidence)] // No booking, slot available -> open
    [InlineData(85.0, true, false, false, true, BarrierTriggerReason.BookingMatched)] // Has booking -> open regardless of general availability
    public void EntryBarrierDecision_WhenSlotUnavailable_FollowsWalkInRules(
        double confidence,
        bool hasBooking,
        bool hasActiveSession,
        bool isSlotAvailable,
        bool expectedOpen,
        BarrierTriggerReason expectedReason)
    {
        var decision = EntryBarrierDecision.Evaluate(confidence, hasBooking, hasActiveSession, isSlotAvailable);

        decision.ShouldOpen.Should().Be(expectedOpen);
        decision.Reason.Should().Be(expectedReason);
    }
}

