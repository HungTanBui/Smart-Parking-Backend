using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Unit tests for <see cref="ConfirmCheckOutCommandHandler"/>.
/// </summary>
public class ConfirmCheckOutCommandHandlerTests
{
    private readonly Mock<IParkingSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ISessionImageStorage> _imageStorageMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLotGatewayMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly ConfirmCheckOutCommandHandler _handler;

    /// <summary>
    /// Initializes test dependencies and the handler under test.
    /// </summary>
    public ConfirmCheckOutCommandHandlerTests()
    {
        _handler = new ConfirmCheckOutCommandHandler(
            _sessionRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _imageStorageMock.Object,
            _parkingLotGatewayMock.Object,
            _notificationsMock.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance,
            FixedTimeProvider.Daytime);
    }

    /// <summary>
    /// Helper method to create an active test parking session.
    /// </summary>
    /// <param name="lotId">Optional lot ID.</param>
    /// <returns>A new active parking session instance.</returns>
    private static ParkingSession CreateActiveSession(Guid? lotId = null)
    {
        return ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: lotId ?? Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "G-A01",
            entryLicensePlate: "51K-882.99",
            entryFullImagePath: "sessions/test/entry-full.jpg",
            entryCroppedPlatePath: "sessions/test/entry-plate.jpg",
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-60));
    }

    /// <summary>
    /// Tests that checkout with a valid SessionId completes session and releases the slot.
    /// </summary>
    [Fact]
    public async Task Handle_WithSessionId_ShouldCompleteCheckOutAndReleaseSlot()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        _imageStorageMock
            .Setup(s => s.UploadAsync(session.Id, "exit-full", It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("sessions/test/exit-full.jpg");

        var command = new ConfirmCheckOutCommand(
            SessionId: session.Id,
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            TotalFeeVnd: 30_000,
            // Real JPEG magic bytes: exit images are now checked by content (M12).
            FullImageBytes: new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 },
            FullImageContentType: "image/jpeg",
            CroppedPlateDataUrl: null,
            ParkingLotId: lotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff User");

        // Act
        var result = await _handler.Handle(command with { ExitTicketCode = session.SessionCode }, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be(ParkingSessionStatus.Completed.ToString());
        result.TotalFeeVnd.Should().Be(30_000);

        _sessionRepositoryMock.Verify(r => r.UpdateAsync(session, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _parkingLotGatewayMock.Verify(g => g.ReleaseSlotAsync(session.SlotId, session.SlotCode, session.ParkingLotId, session.Id, It.IsAny<CancellationToken>()), Times.Once);
        // Walk-in vehicle without a registered owner: nobody to notify.
        _notificationsMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Tests that the registered owner is notified once the checkout is saved.
    /// </summary>
    [Fact]
    public async Task Handle_WhenVehicleHasOwner_ShouldNotifyOwnerWithoutPlate()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(), parkingLotId: Guid.NewGuid(), slotId: Guid.NewGuid(), slotCode: "G-A01",
            entryLicensePlate: "51K-882.99", entryFullImagePath: "e.jpg", entryCroppedPlatePath: null,
            entryConfidence: 95.0, entryAutoAccepted: true, pricing: SessionPricingSnapshot.Default,
            ownerUserId: ownerId, entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-60));
        _sessionRepositoryMock.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var command = new ConfirmCheckOutCommand(
            SessionId: session.Id, EntryLicensePlate: null!, ExitLicensePlate: "51K-882.99", AssignedSlot: null,
            Confidence: 95.0, TotalFeeVnd: 30_000, FullImageBytes: null, FullImageContentType: null,
            CroppedPlateDataUrl: null, ParkingLotId: null, StaffUserId: Guid.NewGuid(), StaffName: "Staff");

        // Act
        await _handler.Handle(command with { ExitTicketCode = session.SessionCode }, CancellationToken.None);

        // Assert
        _notificationsMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.UserId == ownerId && m.DedupKey == $"session:{session.Id}:checkout"
                && m.SendEmail && !m.Body.Contains("882") && m.Body.Contains("**G-A01**") && m.Body.Contains("30") && m.LinkUrl == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Tests that the owner is notified only after the checkout is saved and the slot is released.
    /// </summary>
    [Fact]
    public async Task Handle_WhenVehicleHasOwner_ShouldNotifyAfterCommitAndSlotRelease()
    {
        // Arrange
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(), parkingLotId: Guid.NewGuid(), slotId: Guid.NewGuid(), slotCode: "G-A01",
            entryLicensePlate: "51K-882.99", entryFullImagePath: "e.jpg", entryCroppedPlatePath: null,
            entryConfidence: 95.0, entryAutoAccepted: true, pricing: SessionPricingSnapshot.Default,
            ownerUserId: Guid.NewGuid(), entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-60));
        _sessionRepositoryMock.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        var calls = new List<string>();
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).Callback(() => calls.Add("commit")).ReturnsAsync(1);
        _parkingLotGatewayMock.Setup(g => g.ReleaseSlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("release")).ReturnsAsync((ReleaseSlotResult)null!);
        _notificationsMock.Setup(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("notify")).Returns(Task.CompletedTask);

        var command = new ConfirmCheckOutCommand(
            SessionId: session.Id, EntryLicensePlate: null!, ExitLicensePlate: "51K-882.99", AssignedSlot: null,
            Confidence: 95.0, TotalFeeVnd: 30_000, FullImageBytes: null, FullImageContentType: null,
            CroppedPlateDataUrl: null, ParkingLotId: null, StaffUserId: Guid.NewGuid(), StaffName: "Staff");

        // Act
        await _handler.Handle(command with { ExitTicketCode = session.SessionCode }, CancellationToken.None);

        // Assert
        calls.Should().Equal("commit", "release", "notify");
    }

    /// <summary>
    /// Tests fallback lookup by EntryLicensePlate when SessionId is not provided.
    /// </summary>
    [Fact]
    public async Task Handle_WithFallbackToEntryPlate_ShouldFindSessionAndCheckOut()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var command = new ConfirmCheckOutCommand(
            SessionId: null,
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: null,
            Confidence: 90.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: lotId);

        // Act
        var result = await _handler.Handle(command with { ExitTicketCode = session.SessionCode }, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().Be(session.Id);
    }

    /// <summary>
    /// Tests fallback lookup by ExitLicensePlate when EntryLicensePlate is empty.
    /// </summary>
    [Fact]
    public async Task Handle_WithFallbackToExitPlate_ShouldFindSessionAndCheckOut()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var command = new ConfirmCheckOutCommand(
            SessionId: null,
            EntryLicensePlate: string.Empty,
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: null,
            Confidence: 90.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: lotId);

        // Act
        var result = await _handler.Handle(command with { ExitTicketCode = session.SessionCode }, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().Be(session.Id);
    }

    /// <summary>
    /// Tests fallback lookup by AssignedSlot when license plates fail to match.
    /// The exit plate differs from the entry plate, so the operator must confirm the mismatch (M22).
    /// </summary>
    [Fact]
    public async Task Handle_WithFallbackToAssignedSlot_ShouldFindSessionAndCheckOut()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveBySlotCodeAsync("G-A01", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var command = new ConfirmCheckOutCommand(
            SessionId: null,
            EntryLicensePlate: string.Empty,
            ExitLicensePlate: "UNKNOWN",
            AssignedSlot: "G-A01",
            Confidence: 50.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: lotId,
            ConfirmPlateMismatch: true);

        // Act
        var result = await _handler.Handle(command with { ExitTicketCode = session.SessionCode }, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().Be(session.Id);
    }

    /// <summary>
    /// Tests that NotFoundException is thrown if no active session is found.
    /// </summary>
    [Fact]
    public async Task Handle_WhenSessionNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        var command = new ConfirmCheckOutCommand(
            SessionId: Guid.NewGuid(),
            EntryLicensePlate: "51K-999.99",
            ExitLicensePlate: "51K-999.99",
            AssignedSlot: null,
            Confidence: 90.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => _handler.Handle(command, CancellationToken.None));
    }

    /// <summary>
    /// Tests that ConflictException is thrown if the session belongs to another parking lot.
    /// </summary>
    [Fact]
    public async Task Handle_WhenSessionBelongsToDifferentLot_ShouldThrowConflictException()
    {
        // Arrange
        var actualLotId = Guid.NewGuid();
        var differentLotId = Guid.NewGuid();
        var session = CreateActiveSession(actualLotId);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var command = new ConfirmCheckOutCommand(
            SessionId: session.Id,
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: null,
            Confidence: 90.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: differentLotId);

        // Act & Assert
        await Assert.ThrowsAsync<ConflictException>(() => _handler.Handle(command with { ExitTicketCode = session.SessionCode }, CancellationToken.None));
    }

    /// <summary>
    /// Tests that ConflictException is thrown if the session has already been completed.
    /// </summary>
    [Fact]
    public async Task Handle_WhenSessionAlreadyCompleted_ShouldThrowConflictException()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId);
        session.CompleteCheckOut("51K-882.99", null, null, 95.0);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var command = new ConfirmCheckOutCommand(
            SessionId: session.Id,
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: null,
            Confidence: 90.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: lotId);

        // Act & Assert
        await Assert.ThrowsAsync<ConflictException>(() => _handler.Handle(command with { ExitTicketCode = session.SessionCode }, CancellationToken.None));
    }

    /// <summary>
    /// Tests that cropped exit plate data URL is uploaded when present.
    /// </summary>
    [Fact]
    public async Task Handle_WithCroppedExitPlateDataUrl_ShouldUploadCroppedExitImage()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId);
        // Real PNG magic bytes: exit images are now checked by content (M12).
        var base64Data = Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var dataUrl = $"data:image/png;base64,{base64Data}";

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        _imageStorageMock
            .Setup(s => s.UploadAsync(session.Id, "exit-plate", It.IsAny<byte[]>(), "image/png", It.IsAny<CancellationToken>()))
            .ReturnsAsync("sessions/test/exit-plate.png");

        var command = new ConfirmCheckOutCommand(
            SessionId: session.Id,
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: null,
            Confidence: 95.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: dataUrl,
            ParkingLotId: lotId);

        // Act
        var result = await _handler.Handle(command with { ExitTicketCode = session.SessionCode }, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        _imageStorageMock.Verify(s => s.UploadAsync(session.Id, "exit-plate", It.IsAny<byte[]>(), "image/png", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that checking out a session with a pending violation cancels the violation and releases its penalty slot hold.
    /// </summary>
    [Fact]
    public async Task Handle_WhenPendingViolationExists_CancelsViolationAndReleasesPenaltyHold()
    {
        var lotId = Guid.NewGuid();
        var penaltySlotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId);
        var violation = SlotViolationRecord.CreateOverstayPending(session, penaltySlotId, "G-P01", FixedTimeProvider.DaytimeUtc.AddMinutes(-5));

        var violationRepoMock = new Mock<ISlotViolationRepository>();
        violationRepoMock
            .Setup(r => r.ListPendingBySessionAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([violation]);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        _parkingLotGatewayMock
            .Setup(g => g.ReleasePenaltyHoldAsync(lotId, penaltySlotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleasePenaltyHoldResult(true, "Released"));

        var handler = new ConfirmCheckOutCommandHandler(
            _sessionRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _imageStorageMock.Object,
            _parkingLotGatewayMock.Object,
            _notificationsMock.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance,
            FixedTimeProvider.Daytime,
            violationRepository: violationRepoMock.Object);

        var command = new ConfirmCheckOutCommand(
            SessionId: session.Id,
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: lotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff User",
            ExitTicketCode: session.SessionCode);

        var result = await handler.Handle(command, CancellationToken.None);

        result.Status.Should().Be(ParkingSessionStatus.Completed.ToString());
        violation.Status.Should().Be(ViolationRelocationStatus.Cancelled);
        violation.Notes.Should().Contain("Xe đã ra trước khi di dời");
        violationRepoMock.Verify(r => r.UpdateAsync(violation, It.IsAny<CancellationToken>()), Times.Once);
        _parkingLotGatewayMock.Verify(g => g.ReleasePenaltyHoldAsync(lotId, penaltySlotId, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeast(2));
    }

    /// <summary>
    /// Verifies that failures while cancelling a pending violation or releasing its hold never fail checkout.
    /// </summary>
    [Fact]
    public async Task Handle_WhenPendingViolationCleanupFails_StillCompletesCheckOut()
    {
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId);

        var violationRepoMock = new Mock<ISlotViolationRepository>();
        violationRepoMock
            .Setup(r => r.ListPendingBySessionAsync(session.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Transient DB glitch"));

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var handler = new ConfirmCheckOutCommandHandler(
            _sessionRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _imageStorageMock.Object,
            _parkingLotGatewayMock.Object,
            _notificationsMock.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance,
            FixedTimeProvider.Daytime,
            violationRepository: violationRepoMock.Object);

        var command = new ConfirmCheckOutCommand(
            SessionId: session.Id,
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: lotId,
            ExitTicketCode: session.SessionCode);

        var result = await handler.Handle(command, CancellationToken.None);

        result.Status.Should().Be(ParkingSessionStatus.Completed.ToString());
    }
}

