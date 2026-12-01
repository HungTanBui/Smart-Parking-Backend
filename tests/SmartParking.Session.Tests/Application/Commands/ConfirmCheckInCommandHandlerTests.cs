using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Unit tests for <see cref="ConfirmCheckInCommandHandler"/>.
/// </summary>
public class ConfirmCheckInCommandHandlerTests
{
    private readonly Mock<IParkingSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ISessionImageStorage> _imageStorageMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLotGatewayMock = new();
    private readonly Mock<IVehicleGrpcGateway> _vehicleGatewayMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly ConfirmCheckInCommandHandler _handler;

    /// <summary>
    /// Initializes test dependencies and the handler under test.
    /// </summary>
    public ConfirmCheckInCommandHandlerTests()
    {
        _handler = new ConfirmCheckInCommandHandler(
            _sessionRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _imageStorageMock.Object,
            _parkingLotGatewayMock.Object,
            _vehicleGatewayMock.Object,
            _notificationsMock.Object,
            NullLogger<ConfirmCheckInCommandHandler>.Instance);
    }

    /// <summary>
    /// Tests that a valid check-in command creates a session, occupies slot, and returns DTO.
    /// </summary>
    [Fact]
    public async Task Handle_WithValidRequest_ShouldCreateSessionAndOccupySlot()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var plate = "51K-882.99";
        var slotCode = "G-A01";

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        _parkingLotGatewayMock
            .Setup(g => g.OccupySlotAsync(lotId, slotCode, It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "Occupied", slotId, slotCode, lotId, SessionPricingSnapshot.Default));

        _imageStorageMock
            .Setup(s => s.UploadAsync(It.IsAny<Guid>(), "entry-full", It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("sessions/test/entry-full.jpg");

        var command = new ConfirmCheckInCommand(
            LicensePlate: plate,
            AssignedSlot: slotCode,
            Confidence: 96.0,
            AutoAccepted: true,
            // Real JPEG magic bytes: entry images are now checked by content (M12).
            FullImageBytes: new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 },
            FullImageContentType: "image/jpeg",
            CroppedPlateDataUrl: null,
            BodyType: "SUV",
            ParkingLotId: lotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff User");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.EntryLicensePlate.Should().Be("51K-882.99");
        result.SlotCode.Should().Be("G-A01");
        result.ParkingLotId.Should().Be(lotId);

        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that lookups and both image uploads can start before any of them finishes.
    /// </summary>
    [Fact]
    public async Task Handle_WaitsForConcurrentLookupsAndUploadsBeforeSaving()
    {
        var lotId = Guid.NewGuid();
        const string slotCode = "G-A01";
        var bookings = new Mock<IPrepaidBookingLookup>();
        var allStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var startedCount = 0;

        _parkingLotGatewayMock.Setup(g => g.OccupySlotAsync(
            lotId, slotCode, It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "Occupied", Guid.NewGuid(), slotCode, lotId, SessionPricingSnapshot.Default));
        _vehicleGatewayMock.Setup(g => g.GetVehicleByPlateAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() => FinishAsync<RegisteredVehicleInfo?>(null));
        _imageStorageMock.Setup(s => s.UploadAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((Guid _, string key, byte[] _, string _, CancellationToken _) => FinishAsync($"sessions/test/{key}.jpg"));
        bookings.Setup(g => g.FindAsync(It.IsAny<string>(), lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Returns(() => FinishAsync<PrepaidBookingInfo?>(new PrepaidBookingInfo(Guid.NewGuid(), "RES-1", 30_000)));

        var handler = new ConfirmCheckInCommandHandler(
            _sessionRepositoryMock.Object, _unitOfWorkMock.Object, _imageStorageMock.Object, _parkingLotGatewayMock.Object,
            _vehicleGatewayMock.Object, _notificationsMock.Object, NullLogger<ConfirmCheckInCommandHandler>.Instance, bookings.Object);
        var command = new ConfirmCheckInCommand("51K-882.99", slotCode, 96, true,
            [0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg", "data:image/jpeg;base64,/9j/4A==", ParkingLotId: lotId);

        var pending = handler.Handle(command, CancellationToken.None);
        try
        {
            await allStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
            _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
        finally
        {
            finish.SetResult();
            await pending;
        }

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        // Hold each operation until the test has observed all of them starting.
        async Task<T> FinishAsync<T>(T result)
        {
            if (Interlocked.Increment(ref startedCount) == 4)
            {
                allStarted.SetResult();
            }

            await finish.Task;
            return result;
        }
    }

    /// <summary>
    /// Tests that cropped plate data URL is decoded and uploaded if provided.
    /// </summary>
    [Fact]
    public async Task Handle_WithCroppedPlateDataUrl_ShouldUploadCroppedPlate()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var plate = "51K-882.99";
        var slotCode = "G-A01";
        // Real PNG magic bytes: entry images are now checked by content (M12).
        var base64Data = Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var dataUrl = $"data:image/png;base64,{base64Data}";

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        _parkingLotGatewayMock
            .Setup(g => g.OccupySlotAsync(lotId, slotCode, It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "Occupied", slotId, slotCode, lotId, SessionPricingSnapshot.Default));

        _imageStorageMock
            .Setup(s => s.UploadAsync(It.IsAny<Guid>(), "entry-plate", It.IsAny<byte[]>(), "image/png", It.IsAny<CancellationToken>()))
            .ReturnsAsync("sessions/test/entry-plate.png");

        var command = new ConfirmCheckInCommand(
            LicensePlate: plate,
            AssignedSlot: slotCode,
            Confidence: 96.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: dataUrl,
            ParkingLotId: lotId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        _imageStorageMock.Verify(s => s.UploadAsync(It.IsAny<Guid>(), "entry-plate", It.IsAny<byte[]>(), "image/png", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Tests that an invalid license plate throws a BadRequestException.
    /// </summary>
    [Fact]
    public async Task Handle_WithInvalidPlate_ShouldThrowBadRequestException()
    {
        // Arrange
        var command = new ConfirmCheckInCommand(
            LicensePlate: "   ",
            AssignedSlot: "G-A01",
            Confidence: 90.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        // Act & Assert
        await Assert.ThrowsAsync<BadRequestException>(() => _handler.Handle(command, CancellationToken.None));
    }

    /// <summary>
    /// Tests that if an active session already exists for the vehicle, a ConflictException is thrown.
    /// </summary>
    [Fact]
    public async Task Handle_WhenActiveSessionAlreadyExists_ShouldThrowConflictException()
    {
        // Arrange
        var existing = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var command = new ConfirmCheckInCommand(
            LicensePlate: "51K-882.99",
            AssignedSlot: "G-A02",
            Confidence: 95.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        // Act & Assert
        await Assert.ThrowsAsync<ConflictException>(() => _handler.Handle(command, CancellationToken.None));
    }

    /// <summary>
    /// Tests that when the vehicle has an active session in another parking lot, the conflict message names that lot.
    /// </summary>
    [Fact]
    public async Task Handle_WhenActiveSessionInOtherLot_ShouldThrowConflictWithOtherLotName()
    {
        // Arrange
        var otherLotId = Guid.NewGuid();
        var currentLotId = Guid.NewGuid();
        var existing = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), otherLotId, Guid.NewGuid(), "A-05", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        _parkingLotGatewayMock
            .Setup(g => g.GetParkingLotNameAsync(otherLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bãi xe nhiều tầng A");

        var command = new ConfirmCheckInCommand(
            LicensePlate: "51K-882.99",
            AssignedSlot: "G-A02",
            Confidence: 95.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: currentLotId);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<ConflictException>(() => _handler.Handle(command, CancellationToken.None));
        ex.Message.Should().Contain("bãi khác").And.Contain("Bãi xe nhiều tầng A").And.Contain("A-05");
    }

    /// <summary>
    /// Tests that if slot occupation fails via gRPC, a BadRequestException is thrown.
    /// </summary>
    [Fact]
    public async Task Handle_WhenSlotOccupyFails_ShouldThrowBadRequestException()
    {
        // Arrange
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        _parkingLotGatewayMock
            .Setup(g => g.OccupySlotAsync(It.IsAny<Guid?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(false, "Slot already occupied", Guid.Empty, string.Empty, Guid.Empty, SessionPricingSnapshot.Default));

        var command = new ConfirmCheckInCommand(
            LicensePlate: "51K-882.99",
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<BadRequestException>(() => _handler.Handle(command, CancellationToken.None));
        ex.Message.Should().Contain("Slot already occupied");
    }

    /// <summary>
    /// Tests that registered vehicle information is linked to session when found.
    /// </summary>
    [Fact]
    public async Task Handle_WhenRegisteredVehicleFound_ShouldLinkVehicleAndOwner()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        ParkingSession? addedSession = null;

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        _sessionRepositoryMock
            .Setup(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()))
            .Callback<ParkingSession, CancellationToken>((s, _) => addedSession = s)
            .Returns(Task.CompletedTask);

        _parkingLotGatewayMock
            .Setup(g => g.OccupySlotAsync(lotId, "G-A01", It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "Occupied", slotId, "G-A01", lotId, SessionPricingSnapshot.Default));

        _vehicleGatewayMock
            .Setup(v => v.GetVehicleByPlateAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RegisteredVehicleInfo("veh-123", ownerId, "51K-882.99", "Car"));

        var command = new ConfirmCheckInCommand(
            LicensePlate: "51K-882.99",
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: lotId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        addedSession.Should().NotBeNull();
        addedSession!.RegisteredVehicleId.Should().Be("veh-123");
        addedSession.OwnerUserId.Should().Be(ownerId);
        _notificationsMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.UserId == ownerId && m.Category == "Session"
                && m.DedupKey == $"session:{addedSession.Id}:checkin" && !m.Body.Contains("882") && m.LinkUrl == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Tests TryDecodeDataUrl edge cases with null, empty, or invalid formatting.
    /// </summary>
    [Fact]
    public void TryDecodeDataUrl_WithInvalidOrEmpty_ReturnsNull()
    {
        ConfirmCheckInCommandHandler.TryDecodeDataUrl(null, out _).Should().BeNull();
        ConfirmCheckInCommandHandler.TryDecodeDataUrl("   ", out _).Should().BeNull();
        ConfirmCheckInCommandHandler.TryDecodeDataUrl("data:invalid", out _).Should().BeNull();
        ConfirmCheckInCommandHandler.TryDecodeDataUrl("not-base-64!!!", out _).Should().BeNull();
        ConfirmCheckInCommandHandler.TryDecodeDataUrl("data:image/png;base64,invalid-base-64!!!", out _).Should().BeNull();

        var validNoSemi = ConfirmCheckInCommandHandler.TryDecodeDataUrl("data:image/png,AQID", out var mimeDefault);
        validNoSemi.Should().NotBeNull();
        mimeDefault.Should().Be("image/jpeg");

        var valid = ConfirmCheckInCommandHandler.TryDecodeDataUrl("data:image/png;base64,AQID", out var mime);
        valid.Should().NotBeNull();
        mime.Should().Be("image/png");
    }
}
