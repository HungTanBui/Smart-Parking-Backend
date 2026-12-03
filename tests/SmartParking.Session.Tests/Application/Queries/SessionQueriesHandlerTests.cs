using FluentAssertions;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionDetailById;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionImage;
using SmartParking.Session.Application.Features.Sessions.Queries.LookupBookingForCheckIn;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Queries;

/// <summary>
/// Unit tests for query handlers in the Session service.
/// </summary>
public class SessionQueriesHandlerTests
{
    private readonly Mock<IParkingSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<ISessionImageStorage> _imageStorageMock = new();

    /// <summary>
    /// Helper method to create a test parking session.
    /// </summary>
    /// <returns>A new test session instance.</returns>
    private static ParkingSession CreateTestSession()
    {
        return ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "G-A01",
            entryLicensePlate: "51K-882.99",
            entryFullImagePath: "sessions/entry-full.jpg",
            entryCroppedPlatePath: "sessions/entry-plate.jpg",
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default);
    }

    /// <summary>
    /// Tests that GetActiveSessionByPlateQueryHandler returns DTO with image URLs when found by plate.
    /// </summary>
    [Fact]
    public async Task GetActiveSessionByPlate_WhenFoundByPlate_ReturnsDtoWithImages()
    {
        // Arrange
        var session = CreateTestSession();
        var handler = new GetActiveSessionByPlateQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        _imageStorageMock
            .Setup(s => s.DownloadAsync(session.EntryFullImagePath, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0x1, 0x2 }, "image/jpeg"));

        _imageStorageMock
            .Setup(s => s.DownloadAsync(session.EntryCroppedPlatePath!, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0x3, 0x4 }, "image/jpeg"));

        var query = new GetActiveSessionByPlateQuery("51K-882.99");

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.Id.Should().Be(session.Id);
        result.EntryFullImageUrl.Should().StartWith("data:image/jpeg;base64,");
    }

    [Fact]
    public async Task GetActiveSessionByPlate_CoversNullPathsAndMissingStoredPlateBranches()
    {
        var handler = new GetActiveSessionByPlateQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        // 1. Session with empty EntryFullImagePath and null EntryCroppedPlatePath
        var sessionNoFull = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99",
            string.Empty, null, 95.0, true, SessionPricingSnapshot.Default);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sessionNoFull);

        var res1 = await handler.Handle(new GetActiveSessionByPlateQuery("51K-882.99"), CancellationToken.None);
        res1.Should().NotBeNull();

        // 2. Session with EntryFullImagePath present and EntryCroppedPlatePath present, but DownloadAsync for plate returns null
        var sessionPlateMissing = CreateTestSession();
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sessionPlateMissing);
        _imageStorageMock
            .Setup(s => s.DownloadAsync(sessionPlateMissing.EntryFullImagePath, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0x1, 0x2 }, "image/jpeg"));
        _imageStorageMock
            .Setup(s => s.DownloadAsync(sessionPlateMissing.EntryCroppedPlatePath!, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoredSessionImage?)null);

        var res2 = await handler.Handle(new GetActiveSessionByPlateQuery("51K-882.99"), CancellationToken.None);
        res2!.EntryCroppedPlateUrl.Should().StartWith("data:image/jpeg;base64,");
    }

    /// <summary>
    /// Tests that GetActiveSessionByPlateQueryHandler finds session by slot code when plate is empty.
    /// </summary>
    [Fact]
    public async Task GetActiveSessionByPlate_WhenFoundBySlotCode_ReturnsDto()
    {
        // Arrange
        var session = CreateTestSession();
        var handler = new GetActiveSessionByPlateQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveBySlotCodeAsync("G-A01", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var query = new GetActiveSessionByPlateQuery(null, "G-A01");

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.SlotCode.Should().Be("G-A01");
    }

    /// <summary>
    /// Tests that GetActiveSessionByPlateQueryHandler returns null when session is not found.
    /// </summary>
    [Fact]
    public async Task GetActiveSessionByPlate_WhenNotFound_ReturnsNull()
    {
        // Arrange
        var handler = new GetActiveSessionByPlateQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        var query = new GetActiveSessionByPlateQuery("51K-999.99");

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }

    /// <summary>
    /// Tests that GetSessionDetailByIdQueryHandler returns detail DTO when session is found.
    /// </summary>
    [Fact]
    public async Task GetSessionDetailById_WhenFound_ReturnsDetailDto()
    {
        // Arrange
        var session = CreateTestSession();
        var handler = new GetSessionDetailByIdQueryHandler(_sessionRepositoryMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var query = new GetSessionDetailByIdQuery(session.Id);

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().Be(session.Id);
        result.EntryLicensePlate.Should().Be("51K-882.99");
    }

    /// <summary>
    /// Tests that GetSessionDetailByIdQueryHandler throws NotFoundException when session is not found.
    /// </summary>
    [Fact]
    public async Task GetSessionDetailById_WhenNotFound_ThrowsNotFoundException()
    {
        // Arrange
        var sessionId = Guid.NewGuid();
        var handler = new GetSessionDetailByIdQueryHandler(_sessionRepositoryMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        var query = new GetSessionDetailByIdQuery(sessionId);

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(query, CancellationToken.None));
    }

    /// <summary>
    /// Tests that GetSessionHistoryQueryHandler returns paged sessions with calculated total pages.
    /// </summary>
    [Fact]
    public async Task GetSessionHistory_ShouldReturnPagedHistoryDto()
    {
        // Arrange
        var session = CreateTestSession();
        var handler = new GetSessionHistoryQueryHandler(_sessionRepositoryMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetHistoryPagedAsync("51K", "active", null, 1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<ParkingSession> { session }, 25));
        _sessionRepositoryMock
            .Setup(r => r.GetSessionIdsWithLostTicketAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        var query = new GetSessionHistoryQuery("51K", "active", null, Page: 1, PageSize: 10);

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Items.Should().HaveCount(1);
        result.TotalCount.Should().Be(25);
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(10);
        result.TotalPages.Should().Be(3);
    }

    /// <summary>The history handler flags exactly the page's sessions that reported a lost ticket.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task GetSessionHistory_MarksOnlySessionsWithLostTicketDocuments()
    {
        var withLostTicket = CreateTestSession();
        var plain = CreateTestSession();
        _sessionRepositoryMock
            .Setup(r => r.GetHistoryPagedAsync(null, "LostTicket", null, 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<ParkingSession> { withLostTicket, plain }, 2));
        _sessionRepositoryMock
            .Setup(r => r.GetSessionIdsWithLostTicketAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { withLostTicket.Id });

        var result = await new GetSessionHistoryQueryHandler(_sessionRepositoryMock.Object)
            .Handle(new GetSessionHistoryQuery(null, "LostTicket", null, 1, 20), CancellationToken.None);

        result.Items.Should().HaveCount(2);
        result.Items.Single(x => x.Id == withLostTicket.Id).HasLostTicket.Should().BeTrue();
        result.Items.Single(x => x.Id == plain.Id).HasLostTicket.Should().BeFalse();
        _sessionRepositoryMock.Verify(r => r.GetSessionIdsWithLostTicketAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(withLostTicket.Id) && ids.Contains(plain.Id)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Tests that GetSessionImageQueryHandler returns image stream when valid image exists.
    /// </summary>
    [Fact]
    public async Task GetSessionImage_ValidImageType_ReturnsStoredImage()
    {
        // Arrange
        var session = CreateTestSession();
        var handler = new GetSessionImageQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        _imageStorageMock
            .Setup(s => s.DownloadAsync(session.EntryFullImagePath, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0x1, 0x2 }, "image/jpeg"));

        var query = new GetSessionImageQuery(session.Id, "entry-full");

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.ContentType.Should().Be("image/jpeg");
        result.Bytes.Should().Equal(new byte[] { 0x1, 0x2 });
    }

    /// <summary>
    /// Tests that GetSessionImageQueryHandler throws BadRequestException for unsupported image types.
    /// </summary>
    [Fact]
    public async Task GetSessionImage_InvalidImageType_ThrowsBadRequestException()
    {
        // Arrange
        var session = CreateTestSession();
        var handler = new GetSessionImageQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var query = new GetSessionImageQuery(session.Id, "invalid-type");

        // Act & Assert
        await Assert.ThrowsAsync<BadRequestException>(() => handler.Handle(query, CancellationToken.None));
    }

    /// <summary>
    /// Tests that GetSessionImageQueryHandler throws NotFoundException if image is missing in storage.
    /// </summary>
    [Fact]
    public async Task GetSessionImage_MissingInStorage_ThrowsNotFoundException()
    {
        // Arrange
        var session = CreateTestSession();
        var handler = new GetSessionImageQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        _imageStorageMock
            .Setup(s => s.DownloadAsync(session.EntryFullImagePath, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StoredSessionImage?)null);

        var query = new GetSessionImageQuery(session.Id, "entry-full");

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(query, CancellationToken.None));
    }

    [Fact]
    public async Task GetSessionImage_SessionNotFound_ThrowsNotFoundException()
    {
        var sessionId = Guid.NewGuid();
        var handler = new GetSessionImageQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        var query = new GetSessionImageQuery(sessionId, "entry-full");

        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(query, CancellationToken.None));
    }

    [Fact]
    public async Task GetSessionImage_EntryPlateFallback_WhenCroppedPathNull_UsesFullImagePath()
    {
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99",
            "sessions/entry-full.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        var handler = new GetSessionImageQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        _imageStorageMock
            .Setup(s => s.DownloadAsync("sessions/entry-full.jpg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0x9, 0x8 }, "image/jpeg"));

        var query = new GetSessionImageQuery(session.Id, "entry-plate");

        var result = await handler.Handle(query, CancellationToken.None);

        result.Should().NotBeNull();
        result.Bytes.Should().Equal(new byte[] { 0x9, 0x8 });
    }

    [Fact]
    public async Task GetSessionImage_ExitImages_ReturnsStoredImage()
    {
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99",
            "sessions/entry-full.jpg", "sessions/entry-plate.jpg", 95.0, true, SessionPricingSnapshot.Default);

        session.CompleteCheckOut("51K-882.99", "sessions/exit-full.jpg", "sessions/exit-plate.jpg", 95.0, Guid.NewGuid(), "Staff");

        var handler = new GetSessionImageQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        _imageStorageMock
            .Setup(s => s.DownloadAsync("sessions/exit-full.jpg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0x7, 0x7 }, "image/jpeg"));

        _imageStorageMock
            .Setup(s => s.DownloadAsync("sessions/exit-plate.jpg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0x6, 0x6 }, "image/jpeg"));

        var resultFull = await handler.Handle(new GetSessionImageQuery(session.Id, "exit-full"), CancellationToken.None);
        var resultPlate = await handler.Handle(new GetSessionImageQuery(session.Id, "exit-plate"), CancellationToken.None);

        resultFull.Bytes.Should().Equal(new byte[] { 0x7, 0x7 });
        resultPlate.Bytes.Should().Equal(new byte[] { 0x6, 0x6 });
    }

    [Fact]
    public async Task GetSessionImage_WhenPathMissing_ThrowsNotFoundException()
    {
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99",
            "sessions/entry-full.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        var handler = new GetSessionImageQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object);

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var query = new GetSessionImageQuery(session.Id, "exit-full"); // session is active, no exit-full yet

        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(query, CancellationToken.None));
    }

    /// <summary>
    /// Verifies that LookupBookingForCheckIn reports when the vehicle already has an active session in another lot.
    /// </summary>
    [Fact]
    public async Task LookupBookingForCheckIn_WhenActiveSessionInOtherLot_ReturnsOtherLotInfo()
    {
        var currentLotId = Guid.NewGuid();
        var otherLotId = Guid.NewGuid();
        var activeInOtherLot = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), otherLotId, Guid.NewGuid(), "C-08", "51K-882.99",
            "sessions/entry-full.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeInOtherLot);

        var parkingLotGatewayMock = new Mock<IParkingLotGrpcGateway>();
        parkingLotGatewayMock
            .Setup(g => g.GetParkingLotNameAsync(otherLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bãi xe ngoài trời D");

        var prepaidMock = new Mock<IPrepaidBookingLookup>();
        var handler = new LookupBookingForCheckInQueryHandler(
            prepaidMock.Object,
            _sessionRepositoryMock.Object,
            parkingLotGatewayMock.Object);

        var result = await handler.Handle(
            new LookupBookingForCheckInQuery("51K-882.99", currentLotId),
            CancellationToken.None);

        result.HasActiveBooking.Should().BeFalse();
        result.IsParkedInOtherLot.Should().BeTrue();
        result.ActiveLotName.Should().Be("Bãi xe ngoài trời D");
        result.ActiveSlotCode.Should().BeNull();
        prepaidMock.Verify(
            p => p.FindAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// Verifies that LookupBookingForCheckIn keeps ActiveSlotCode when the active session is in the same lot.
    /// </summary>
    [Fact]
    public async Task LookupBookingForCheckIn_WhenActiveSessionInSameLot_KeepsActiveSlotCode()
    {
        var currentLotId = Guid.NewGuid();
        var activeInSameLot = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), currentLotId, Guid.NewGuid(), "C-08", "51K-882.99",
            "sessions/entry-full.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeInSameLot);

        var prepaidMock = new Mock<IPrepaidBookingLookup>();
        var handler = new LookupBookingForCheckInQueryHandler(
            prepaidMock.Object,
            _sessionRepositoryMock.Object,
            new Mock<IParkingLotGrpcGateway>().Object);

        var result = await handler.Handle(
            new LookupBookingForCheckInQuery("51K-882.99", currentLotId),
            CancellationToken.None);

        result.IsParkedInOtherLot.Should().BeFalse();
        result.ActiveLotName.Should().BeNull();
        result.ActiveSlotCode.Should().Be("C-08");
    }

    /// <summary>
    /// Verifies that GetSessionDetailByIdQueryHandler omits staff identifiers, staff names, and notes for customer callers,
    /// while keeping them for Staff, Manager, and Admin callers.
    /// </summary>
    [Fact]
    public async Task GetSessionDetailById_AsUserRole_OmitsStaffFieldsAndNotes_WhileStaffKeepsThem()
    {
        var checkInStaffId = Guid.NewGuid();
        var checkOutStaffId = Guid.NewGuid();
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "entry.jpg", null,
            95.0, true, SessionPricingSnapshot.Default, checkInStaffId: checkInStaffId, checkInStaffName: "Entry Staff");
        session.CompleteCheckOut("51K-882.99", null, null, 95.0, checkOutStaffId, "Exit Staff", notes: "Lý do chỉnh phí: VIP");

        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var handler = new GetSessionDetailByIdQueryHandler(_sessionRepositoryMock.Object);

        var userDto = await handler.Handle(new GetSessionDetailByIdQuery(session.Id, "User"), CancellationToken.None);
        userDto.CheckInStaffId.Should().BeNull();
        userDto.CheckInStaffName.Should().BeNull();
        userDto.CheckOutStaffId.Should().BeNull();
        userDto.CheckOutStaffName.Should().BeNull();
        userDto.Notes.Should().BeNull();

        foreach (var role in new[] { "Staff", "Manager", "Admin" })
        {
            var operatorDto = await handler.Handle(new GetSessionDetailByIdQuery(session.Id, role), CancellationToken.None);
            operatorDto.CheckInStaffId.Should().Be(checkInStaffId);
            operatorDto.CheckInStaffName.Should().Be("Entry Staff");
            operatorDto.CheckOutStaffId.Should().Be(checkOutStaffId);
            operatorDto.CheckOutStaffName.Should().Be("Exit Staff");
            operatorDto.Notes.Should().Be("Lý do chỉnh phí: VIP");
        }
    }
    [Fact]
    public async Task LookupBooking_NoMatch_ReturnsReason()
    {
        var lookup = new Mock<IPrepaidBookingLookup>();
        var lot = Guid.NewGuid();
        lookup.Setup(x => x.ExplainNoBookingAsync(It.IsAny<string>(), lot, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync("Too early");
        var result = await new LookupBookingForCheckInQueryHandler(lookup.Object).Handle(new LookupBookingForCheckInQuery("51K-882.99", lot), default);
        result.BookingMessage.Should().Be("Too early");
    }

    [Fact]
    public async Task ActiveSession_OverlappingBooking_ShowsPrepaidTicket()
    {
        var session = CreateTestSession();
        var lookup = new Mock<IPrepaidBookingLookup>();
        _sessionRepositoryMock.Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        lookup.Setup(x => x.FindForStayAsync(session.EntryLicensePlate, session.ParkingLotId, session.EntryTimeUtc, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(new PrepaidBookingInfo(Guid.NewGuid(), "RSV", 30000));
        var handler = new GetActiveSessionByPlateQueryHandler(_sessionRepositoryMock.Object, _imageStorageMock.Object, lookup.Object);
        var result = await handler.Handle(new GetActiveSessionByPlateQuery("51K-882.99"), default);
        result!.TicketType.Should().Be("\u0110\u1eb7t tr\u01b0\u1edbc");
    }
}
