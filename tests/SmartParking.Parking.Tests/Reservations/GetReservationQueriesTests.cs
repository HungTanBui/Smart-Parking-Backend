using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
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

        var handler = new GetReservationByIdQueryHandler(_reservationRepoMock.Object);
        var query = new GetReservationByIdQuery(resId, userId, IsStaffOrAdmin: false);

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.SlotCode.Should().Be("C-01");
        result.PlateNumber.Should().Be("51A-88888");
        result.TotalAmount.Should().Be(40_000);
    }

    [Fact]
    public async Task GetReservationById_WhenNonOwnerNotStaffRequests_ShouldThrowUnauthorizedException()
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

        var handler = new GetReservationByIdQueryHandler(_reservationRepoMock.Object);
        var query = new GetReservationByIdQuery(resId, callerId, IsStaffOrAdmin: false);

        // Act
        var act = () => handler.Handle(query, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<UnauthorizedException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_FORBIDDEN);
    }

    [Fact]
    public async Task GetReservationById_WhenNonOwnerStaffRequests_ShouldReturnDto()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var resId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C-01",
            ownerId, "51A-88888", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 40_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var handler = new GetReservationByIdQueryHandler(_reservationRepoMock.Object);
        var query = new GetReservationByIdQuery(resId, staffId, IsStaffOrAdmin: true);

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
    }

    [Fact]
    public async Task GetReservationById_WhenNotFound_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        var resId = Guid.NewGuid();
        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Reservation?)null);

        var handler = new GetReservationByIdQueryHandler(_reservationRepoMock.Object);
        var query = new GetReservationByIdQuery(resId, Guid.NewGuid(), false);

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

