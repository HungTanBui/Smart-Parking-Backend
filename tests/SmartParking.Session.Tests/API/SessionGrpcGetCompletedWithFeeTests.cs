using FluentAssertions;
using Grpc.Core;
using MediatR;
using Moq;
using SmartParking.Session.API.Grpc;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Grpc.Session;

namespace SmartParking.Session.Tests.API;

/// <summary>
/// Unit tests for <see cref="SessionGrpcService.GetCompletedSessionsWithFee"/>.
/// </summary>
public class SessionGrpcGetCompletedWithFeeTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IParkingSessionRepository> _repoMock = new();

    private static ParkingSession CreateCompletedSession(DateTime exitTimeUtc, long feeVnd, Guid? ownerId)
    {
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "C-03",
            entryLicensePlate: "51K-882.99",
            entryFullImagePath: "entry.jpg",
            entryCroppedPlatePath: null,
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            ownerUserId: ownerId,
            entryTimeUtc: exitTimeUtc.AddHours(-2));
        session.CompleteCheckOut("51K-882.99", null, null, 95.0, exitTimeUtc: exitTimeUtc, overriddenFeeVnd: feeVnd);
        return session;
    }

    /// <summary>
    /// Verifies valid UTC bounds and limit return mapped completed session items.
    /// </summary>
    [Fact]
    public async Task GetCompletedSessionsWithFee_ValidRequest_ReturnsMappedItems()
    {
        var exitUtc = new DateTime(2026, 11, 20, 10, 30, 0, DateTimeKind.Utc);
        var ownerId = Guid.NewGuid();
        var session = CreateCompletedSession(exitUtc, 40_000, ownerId);

        _repoMock.Setup(r => r.GetCompletedWithFeeAsync(
                new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 11, 21, 0, 0, 0, DateTimeKind.Utc),
                50,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);

        var service = new SessionGrpcService(_senderMock.Object, _repoMock.Object);
        var response = await service.GetCompletedSessionsWithFee(new GetCompletedSessionsWithFeeRequest
        {
            CompletedAfterUtc = "2026-11-20T00:00:00Z",
            CompletedBeforeUtc = "2026-11-21T00:00:00Z",
            Limit = 50
        }, new TestServerCallContext());

        response.Items.Should().ContainSingle();
        var item = response.Items[0];
        item.SessionId.Should().Be(session.Id.ToString());
        item.SessionCode.Should().Be(session.SessionCode);
        item.ParkingLotId.Should().Be(session.ParkingLotId.ToString());
        item.OwnerUserId.Should().Be(ownerId.ToString());
        item.ExitTimeUtc.Should().Be("2026-11-20T10:30:00.000Z");
        item.TotalFeeVnd.Should().Be(40_000);
    }

    /// <summary>
    /// Verifies blank bounds and out-of-range limits default to Min/Max UTC and clamp to 200 or 500.
    /// </summary>
    [Theory]
    [InlineData(0, 200)]
    [InlineData(-10, 200)]
    [InlineData(999, 500)]
    public async Task GetCompletedSessionsWithFee_BlankBoundsAndClampedLimit_AppliesDefaults(int requestedLimit, int expectedLimit)
    {
        _repoMock.Setup(r => r.GetCompletedWithFeeAsync(
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                expectedLimit,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ParkingSession>());

        var service = new SessionGrpcService(_senderMock.Object, _repoMock.Object);
        var response = await service.GetCompletedSessionsWithFee(new GetCompletedSessionsWithFeeRequest
        {
            CompletedAfterUtc = string.Empty,
            CompletedBeforeUtc = string.Empty,
            Limit = requestedLimit
        }, new TestServerCallContext());

        response.Items.Should().BeEmpty();
        _repoMock.Verify(r => r.GetCompletedWithFeeAsync(
            It.Is<DateTime>(d => d == DateTime.MinValue),
            It.Is<DateTime>(d => d == DateTime.MaxValue),
            expectedLimit,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies malformed UTC timestamps throw <see cref="RpcException"/> with <see cref="StatusCode.InvalidArgument"/>.
    /// </summary>
    [Theory]
    [InlineData("not-a-date", "")]
    [InlineData("", "invalid-before")]
    public async Task GetCompletedSessionsWithFee_InvalidTimestamp_ThrowsInvalidArgument(string after, string before)
    {
        var service = new SessionGrpcService(_senderMock.Object, _repoMock.Object);

        var ex = await Assert.ThrowsAsync<RpcException>(() => service.GetCompletedSessionsWithFee(
            new GetCompletedSessionsWithFeeRequest { CompletedAfterUtc = after, CompletedBeforeUtc = before },
            new TestServerCallContext()));

        ex.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    /// <summary>
    /// Verifies calling <see cref="SessionGrpcService.GetCompletedSessionsWithFee"/> without a repository throws <see cref="StatusCode.Internal"/>.
    /// </summary>
    [Fact]
    public async Task GetCompletedSessionsWithFee_WithoutRepository_ThrowsInternal()
    {
        var service = new SessionGrpcService(_senderMock.Object);

        var ex = await Assert.ThrowsAsync<RpcException>(() => service.GetCompletedSessionsWithFee(
            new GetCompletedSessionsWithFeeRequest(),
            new TestServerCallContext()));

        ex.StatusCode.Should().Be(StatusCode.Internal);
    }
}
