using FluentAssertions;
using Grpc.Core;
using MediatR;
using Moq;
using SmartParking.Session.API.Grpc;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByUser;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionForGrpc;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Grpc.Session;

namespace SmartParking.Session.Tests.API;

/// <summary>
/// Unit tests for <see cref="SessionGrpcService"/>.
/// </summary>
public class SessionGrpcServiceTests
{
    private readonly Mock<IParkingSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ISender> _senderMock = new();
    private readonly SessionGrpcService _service;

    /// <summary>
    /// Initializes test dependencies and service under test.
    /// </summary>
    public SessionGrpcServiceTests()
    {
        var getSessionHandler = new GetSessionForGrpcHandler(_sessionRepositoryMock.Object);
        var getActiveByUserHandler = new GetActiveSessionByUserHandler(_sessionRepositoryMock.Object);
        var getLotSessionsHandler = new GetLotSessionIdsForGrpcHandler(_sessionRepositoryMock.Object);
        var getActiveByPlatesHandler = new GetActiveSessionsByPlatesHandler(_sessionRepositoryMock.Object);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetSessionForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetSessionForGrpcQuery q, CancellationToken ct) => getSessionHandler.Handle(q, ct));
        _senderMock
            .Setup(s => s.Send(It.IsAny<GetActiveSessionByUserQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetActiveSessionByUserQuery q, CancellationToken ct) => getActiveByUserHandler.Handle(q, ct));
        _senderMock
            .Setup(s => s.Send(It.IsAny<GetLotSessionIdsForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetLotSessionIdsForGrpcQuery q, CancellationToken ct) => getLotSessionsHandler.Handle(q, ct));
        _senderMock
            .Setup(s => s.Send(It.IsAny<GetActiveSessionsByPlatesQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetActiveSessionsByPlatesQuery q, CancellationToken ct) => getActiveByPlatesHandler.Handle(q, ct));

        _service = new SessionGrpcService(_senderMock.Object, _sessionRepositoryMock.Object, _unitOfWorkMock.Object);
    }

    /// <summary>
    /// Helper method to create a test parking session.
    /// </summary>
    private static ParkingSession CreateTestSession(Guid? ownerId = null)
    {
        return ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "G-A01",
            entryLicensePlate: "51K-882.99",
            entryFullImagePath: "entry.jpg",
            entryCroppedPlatePath: null,
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            ownerUserId: ownerId);
    }

    /// <summary>
    /// Tests that GetSessionById maps session details to proto response when found.
    /// </summary>
    [Fact]
    public async Task GetSessionById_WhenSessionExists_ReturnsMappedProto()
    {
        // Arrange
        var session = CreateTestSession();
        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var request = new GetSessionByIdRequest { SessionId = session.Id.ToString() };
        var context = new TestServerCallContext();

        // Act
        var response = await _service.GetSessionById(request, context);

        // Assert
        response.Should().NotBeNull();
        response.SessionId.Should().Be(session.Id.ToString());
        response.SlotId.Should().Be("G-A01");
        response.VehicleId.Should().Be("51K-882.99");
    }

    /// <summary>
    /// Tests that GetSessionById throws RpcException with InvalidArgument for invalid Guid.
    /// </summary>
    [Fact]
    public async Task GetSessionById_InvalidGuid_ThrowsRpcException()
    {
        // Arrange
        var request = new GetSessionByIdRequest { SessionId = "not-a-guid" };
        var context = new TestServerCallContext();

        // Act & Assert
        var ex = await Assert.ThrowsAsync<RpcException>(() => _service.GetSessionById(request, context));
        ex.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    /// <summary>
    /// Tests that GetSessionById throws RpcException with NotFound when session does not exist.
    /// </summary>
    [Fact]
    public async Task GetSessionById_SessionNotFound_ThrowsRpcException()
    {
        // Arrange
        var sessionId = Guid.NewGuid();
        _sessionRepositoryMock
            .Setup(r => r.GetByIdAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        var request = new GetSessionByIdRequest { SessionId = sessionId.ToString() };
        var context = new TestServerCallContext();

        // Act & Assert
        var ex = await Assert.ThrowsAsync<RpcException>(() => _service.GetSessionById(request, context));
        ex.StatusCode.Should().Be(StatusCode.NotFound);
    }

    /// <summary>
    /// Tests that GetActiveSessionByUser returns active session for user.
    /// </summary>
    [Fact]
    public async Task GetActiveSessionByUser_WithActiveSession_ReturnsActiveSession()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var session = CreateTestSession(userId);

        _sessionRepositoryMock
            .Setup(r => r.GetByOwnerUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSession> { session });

        var request = new GetActiveSessionByUserRequest { UserId = userId.ToString() };
        var context = new TestServerCallContext();

        // Act
        var response = await _service.GetActiveSessionByUser(request, context);

        // Assert
        response.Should().NotBeNull();
        response.SessionId.Should().Be(session.Id.ToString());
    }

    /// <summary>
    /// Tests that GetActiveSessionByUser throws InvalidArgument for non-Guid user ID.
    /// </summary>
    [Fact]
    public async Task GetActiveSessionByUser_InvalidUserId_ThrowsRpcException()
    {
        // Arrange
        var request = new GetActiveSessionByUserRequest { UserId = "invalid-user" };
        var context = new TestServerCallContext();

        // Act & Assert
        var ex = await Assert.ThrowsAsync<RpcException>(() => _service.GetActiveSessionByUser(request, context));
        ex.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    /// <summary>
    /// Tests that GetActiveSessionByUser throws NotFound when user has no parking sessions.
    /// </summary>
    [Fact]
    public async Task GetActiveSessionByUser_NoSessions_ThrowsRpcException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        _sessionRepositoryMock
            .Setup(r => r.GetByOwnerUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSession>());

        var request = new GetActiveSessionByUserRequest { UserId = userId.ToString() };
        var context = new TestServerCallContext();

        // Act & Assert
        var ex = await Assert.ThrowsAsync<RpcException>(() => _service.GetActiveSessionByUser(request, context));
        ex.StatusCode.Should().Be(StatusCode.NotFound);
    }

    /// <summary>
    /// Tests that GetLotSessionIds returns session IDs and enriched vehicle/entry metadata belonging to the requested parking lot.
    /// </summary>
    [Fact]
    public async Task GetLotSessionIds_WhenValidLotId_ReturnsSessionIdsAndMetadata()
    {
        var lotId = Guid.NewGuid();
        var s1 = Guid.NewGuid();
        var s2 = Guid.NewGuid();
        _sessionRepositoryMock
            .Setup(r => r.GetSessionReferenceMetadataByLotAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new LotSessionReferenceMetadata(s1, "51A-111.22", "Car", "ev", EntryAutoAccepted: true, HasReservation: false),
                new LotSessionReferenceMetadata(s2, "51G-333.44", "Car", "gas/oil", EntryAutoAccepted: false, HasReservation: true),
            ]);

        var response = await _service.GetLotSessionIds(
            new GetLotSessionIdsRequest { ParkingLotId = lotId.ToString() },
            new TestServerCallContext());

        response.SessionIds.Should().BeEquivalentTo([s1.ToString(), s2.ToString()]);
        response.Items.Should().HaveCount(2);
        response.Items.Should().Contain(i =>
            i.SessionId == s1.ToString()
            && i.LicensePlate == "51A-111.22"
            && i.VehicleType == "Car"
            && i.BodyType == "ev"
            && i.EntryAutoAccepted
            && !i.HasReservation);
        response.Items.Should().Contain(i =>
            i.SessionId == s2.ToString()
            && i.LicensePlate == "51G-333.44"
            && i.BodyType == "gas/oil"
            && !i.EntryAutoAccepted
            && i.HasReservation);
    }

    /// <summary>
    /// Verifies GetActiveSessionsByPlates normalizes distinct plates and returns active session statuses in one call.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task GetActiveSessionsByPlates_ReturnsNormalizedMatchesInSingleBatch()
    {
        var reservationId = Guid.NewGuid();
        _sessionRepositoryMock
            .Setup(r => r.GetActiveReservationIdsByNormalizedPlatesAsync(
                It.Is<IReadOnlyCollection<string>>(p => p.SequenceEqual(new[] { "51K88299", "30A12345" })),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, Guid?>
            {
                ["51K88299"] = reservationId,
                ["30A12345"] = null
            });

        var request = new GetActiveSessionsByPlatesRequest();
        request.PlateNumbers.Add("51K-882.99");
        request.PlateNumbers.Add(" 51k 88299 ");
        request.PlateNumbers.Add("30A-123.45");

        var response = await _service.GetActiveSessionsByPlates(request, new TestServerCallContext());

        response.Items.Should().HaveCount(2);
        response.Items.Should().Contain(i => i.PlateNumber == "51K88299" && i.HasActiveSession && i.ReservationId == reservationId.ToString());
        response.Items.Should().Contain(i => i.PlateNumber == "30A12345" && i.HasActiveSession && i.ReservationId == string.Empty);
    }

    [Fact]
    public async Task UpdateBookedEndTime_WhenActiveSessionFoundAndLaterTime_ExtendsAndSaves()
    {
        var reservationId = Guid.NewGuid();
        var initialEndUtc = FixedTimeProvider.DaytimeUtc.AddHours(2);
        var extendedEndUtc = initialEndUtc.AddHours(1);
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "entry.jpg", null,
            95.0, true, SessionPricingSnapshot.Default, entryTimeUtc: FixedTimeProvider.DaytimeUtc,
            reservationId: reservationId, bookedEndTimeUtc: initialEndUtc);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByReservationIdAsync(reservationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var response = await _service.UpdateBookedEndTime(
            new UpdateBookedEndTimeRequest
            {
                ReservationId = reservationId.ToString(),
                NewEndTimeUtc = extendedEndUtc.ToString("O")
            },
            new TestServerCallContext());

        response.Success.Should().BeTrue();
        response.SessionFound.Should().BeTrue();
        session.BookedEndTimeUtc.Should().Be(extendedEndUtc);
        _sessionRepositoryMock.Verify(r => r.UpdateAsync(session, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateBookedEndTime_WhenNewEndTimeIsEarlierOrEqual_ReturnsFailureWithoutSaving()
    {
        var reservationId = Guid.NewGuid();
        var initialEndUtc = FixedTimeProvider.DaytimeUtc.AddHours(2);
        var earlierEndUtc = initialEndUtc.AddMinutes(-30);
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "entry.jpg", null,
            95.0, true, SessionPricingSnapshot.Default, entryTimeUtc: FixedTimeProvider.DaytimeUtc,
            reservationId: reservationId, bookedEndTimeUtc: initialEndUtc);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByReservationIdAsync(reservationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var response = await _service.UpdateBookedEndTime(
            new UpdateBookedEndTimeRequest
            {
                ReservationId = reservationId.ToString(),
                NewEndTimeUtc = earlierEndUtc.ToString("O")
            },
            new TestServerCallContext());

        response.Success.Should().BeFalse();
        response.SessionFound.Should().BeTrue();
        session.BookedEndTimeUtc.Should().Be(initialEndUtc);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateBookedEndTime_WhenNoActiveSessionFound_ReturnsSuccessWithSessionFoundFalse()
    {
        var reservationId = Guid.NewGuid();
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByReservationIdAsync(reservationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        var response = await _service.UpdateBookedEndTime(
            new UpdateBookedEndTimeRequest
            {
                ReservationId = reservationId.ToString(),
                NewEndTimeUtc = FixedTimeProvider.DaytimeUtc.AddHours(3).ToString("O")
            },
            new TestServerCallContext());

        response.Success.Should().BeTrue();
        response.SessionFound.Should().BeFalse();
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}

/// <summary>
/// Minimal test implementation of <see cref="ServerCallContext"/> for unit testing gRPC services.
/// </summary>
public class TestServerCallContext : ServerCallContext
{
    private readonly Metadata _requestHeaders = new();
    private readonly CancellationToken _cancellationToken = CancellationToken.None;

    protected override string MethodCore => "TestMethod";
    protected override string HostCore => "localhost";
    protected override string PeerCore => "127.0.0.1";
    protected override DateTime DeadlineCore => DateTime.MaxValue;
    protected override Metadata RequestHeadersCore => _requestHeaders;
    protected override CancellationToken CancellationTokenCore => _cancellationToken;
    protected override Metadata ResponseTrailersCore => new();
    protected override Status StatusCore { get; set; }
    protected override WriteOptions? WriteOptionsCore { get; set; }
    protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());

    protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => null!;
    protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
}
