using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetActiveReservationByUser;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Unit tests for GetReservationById and GetActiveReservationByUser queries.
/// </summary>
public class GetReservationQueriesTests
{
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingLotRepository> _lotRepoMock = new();
    private readonly Mock<IStaffAssignmentRepository> _assignmentRepoMock = new();

    private GetReservationByIdQueryHandler NewHandler()
    {
        _assignmentRepoMock
            .Setup(r => r.GetActiveAssignmentsByStaffIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        return new GetReservationByIdQueryHandler(_reservationRepoMock.Object, new LotAccess(_lotRepoMock.Object, _assignmentRepoMock.Object));
    }

    private static LotCaller AsUser(Guid id) => new(id, IsAdmin: false, IsManager: false, IsStaff: false);

    [Fact]
    public async Task GetReservationById_WhenOwnerRequests_ShouldReturnDto()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var resId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C-01",
            userId, "51A-88888", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 40_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var handler = NewHandler();
        var query = new GetReservationByIdQuery(resId, AsUser(userId));

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.SlotCode.Should().Be("C-01");
        result.PlateNumber.Should().Be("51A-88888");
        result.TotalAmount.Should().Be(40_000);
    }

    [Fact]
    public async Task GetReservationById_WhenNonOwnerNotStaffRequests_ShouldThrowNotFound()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var callerId = Guid.NewGuid();
        var resId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C-01",
            ownerId, "51A-88888", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 40_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var handler = NewHandler();
        var query = new GetReservationByIdQuery(resId, AsUser(callerId));

        // Act
        var act = () => handler.Handle(query, CancellationToken.None);

        // Assert: someone else's reservation answers like a missing one (H14)
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task GetReservationById_StaffOnDutyAtTheLot_ShouldReturnDto_StaffOfAnotherLot_NotFound()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var otherStaffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var resId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            lotId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C-01",
            ownerId, "51A-88888", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 40_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var handler = NewHandler();
        _assignmentRepoMock
            .Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([StaffAssignment.Create(staffId, lotId)]);
        _assignmentRepoMock
            .Setup(r => r.GetActiveAssignmentsByStaffIdAsync(otherStaffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([StaffAssignment.Create(otherStaffId, Guid.NewGuid())]);

        // Act
        var result = await handler.Handle(new GetReservationByIdQuery(resId, new LotCaller(staffId, false, false, true)), CancellationToken.None);
        var act = () => handler.Handle(new GetReservationByIdQuery(resId, new LotCaller(otherStaffId, false, false, true)), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task GetReservationById_WhenNotFound_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        var resId = Guid.NewGuid();
        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Reservation?)null);

        var handler = NewHandler();
        var query = new GetReservationByIdQuery(resId, AsUser(Guid.NewGuid()));

        // Act
        var act = () => handler.Handle(query, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task GetActiveReservationByUser_WhenExists_ShouldReturnDto()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C-02",
            userId, "51A-88888", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 40_000);

        _reservationRepoMock
            .Setup(r => r.GetActiveByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var handler = new GetActiveReservationByUserQueryHandler(_reservationRepoMock.Object);
        var query = new GetActiveReservationByUserQuery(userId);

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.SlotCode.Should().Be("C-02");
    }

    [Fact]
    public async Task GetActiveReservationByUser_WhenNotExists_ShouldReturnNull()
    {
        // Arrange
        var userId = Guid.NewGuid();
        _reservationRepoMock
            .Setup(r => r.GetActiveByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Reservation?)null);

        var handler = new GetActiveReservationByUserQueryHandler(_reservationRepoMock.Object);
        var query = new GetActiveReservationByUserQuery(userId);

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }
}

