using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Tests for <see cref="GetMyReservationsQueryHandler"/> status normalization.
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
}
