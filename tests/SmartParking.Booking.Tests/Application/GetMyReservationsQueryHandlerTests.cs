using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Tests for <see cref="GetMyReservationsQueryHandler"/> status normalization and batch session resolution.
/// </summary>
public class GetMyReservationsQueryHandlerTests
{
    /// <summary>
    /// Verifies <see cref="GetMyReservationsQueryHandler"/> normalizes the <c>"all"</c> status to <c>null</c>
    /// while forwarding an explicit <c>"pending"</c> status unchanged.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetMyReservationsQueryHandler_NormalizesAllAndPendingStatuses()
    {
        var userId = Guid.NewGuid();
        var repo = new Mock<IReservationRepository>();
        repo.Setup(r => r.GetHistoryPagedByUserAsync(userId, It.IsAny<string?>(), null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Array.Empty<Reservation>(), 0));

        var handler = new GetMyReservationsQueryHandler(repo.Object);

        await handler.Handle(new GetMyReservationsQuery(userId, 1, 10, "all", null), CancellationToken.None);
        await handler.Handle(new GetMyReservationsQuery(userId, 1, 10, "pending", null), CancellationToken.None);

        repo.Verify(r => r.GetHistoryPagedByUserAsync(userId, null, null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.GetHistoryPagedByUserAsync(userId, "pending", null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies confirmed reservations resolve check-in status via a single batched gRPC lookup rather than N+1 calls.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Handle_UsesSingleBatchSessionLookup_ForMultipleConfirmedReservations()
    {
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var checkedInHourly = Reservation.CreatePending(
            userId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            Guid.NewGuid(), "51A-111.11", "car4", now.AddHours(-1), now.AddHours(2), 50_000);
        checkedInHourly.MarkAsConfirmed();

        var monthlyActive = Reservation.CreatePending(
            userId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-02",
            Guid.NewGuid(), "51B-222.22", "car4", now.AddHours(-2), now.AddDays(20), 500_000,
            bookingType: BookingType.Monthly);
        monthlyActive.MarkAsConfirmed();

        var waitingFuture = Reservation.CreatePending(
            userId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-03",
            Guid.NewGuid(), "51C-333.33", "car4", now.AddHours(2), now.AddHours(4), 50_000);
        waitingFuture.MarkAsConfirmed();

        var repo = new Mock<IReservationRepository>();
        repo.Setup(r => r.GetHistoryPagedByUserAsync(userId, null, null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new[] { checkedInHourly, monthlyActive, waitingFuture }, 3));

        var sessionClient = new Mock<ISessionActivityClient>();
        sessionClient
            .Setup(c => c.GetActiveSessionsByPlatesAsync(
                It.Is<IReadOnlyCollection<string>>(p => p.Count == 3),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, ActiveSessionPlateInfo>(StringComparer.OrdinalIgnoreCase)
            {
                ["51A11111"] = new(true, checkedInHourly.Id),
                ["51B22222"] = new(true, null)
            });

        var handler = new GetMyReservationsQueryHandler(repo.Object, sessionClient.Object);
        var result = await handler.Handle(new GetMyReservationsQuery(userId, 1, 10, null, null), CancellationToken.None);

        result.Items.Should().HaveCount(3);
        result.Items.Single(i => i.Id == checkedInHourly.Id).Status.Should().Be("Active");
        result.Items.Single(i => i.Id == monthlyActive.Id).Status.Should().Be("Active");
        result.Items.Single(i => i.Id == waitingFuture.Id).Status.Should().Be("Confirmed");

        sessionClient.Verify(
            c => c.GetActiveSessionsByPlatesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()),
            Times.Once);
        sessionClient.Verify(
            c => c.IsParkedUnderReservationAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
        sessionClient.Verify(
            c => c.HasActiveSessionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// Verifies no gRPC calls are issued when returned reservations contain no live confirmed entries.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Handle_SkipsSessionLookup_WhenNoLiveConfirmedReservationsExist()
    {
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var pending = Reservation.CreatePending(
            userId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            Guid.NewGuid(), "51A-111.11", "car4", now.AddHours(1), now.AddHours(3), 50_000);

        var repo = new Mock<IReservationRepository>();
        repo.Setup(r => r.GetHistoryPagedByUserAsync(userId, "pending_payment", null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new[] { pending }, 1));

        var sessionClient = new Mock<ISessionActivityClient>();
        var handler = new GetMyReservationsQueryHandler(repo.Object, sessionClient.Object);

        var result = await handler.Handle(new GetMyReservationsQuery(userId, 1, 10, "pending_payment", null), CancellationToken.None);

        result.Items.Should().HaveCount(1);
        sessionClient.Verify(
            c => c.GetActiveSessionsByPlatesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
