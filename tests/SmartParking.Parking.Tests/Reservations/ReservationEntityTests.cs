using FluentAssertions;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Unit tests for Reservation entity domain logic and lifecycle transitions.
/// </summary>
public class ReservationEntityTests
{
    [Fact]
    public void CreatePending_ShouldInitializeWithPendingStatusAnd15MinuteHold()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var start = now.AddHours(1);
        var end = now.AddHours(3);

        // Act
        var res = Reservation.CreatePending(
            lotId, floorId, zoneId, slotId, "A-12",
            userId, "51A-99999", "car4", start, end,
            totalAmount: 50_000, holdDurationMinutes: 15);

        // Assert
        res.Id.Should().NotBeEmpty();
        res.ReservationCode.Should().StartWith("RES-");
        res.Status.Should().Be(ReservationStatus.Pending);
        res.TotalAmount.Should().Be(50_000);
        res.HoldExpiresAt.Should().BeAfter(now.AddMinutes(14)).And.BeBefore(now.AddMinutes(16));
        res.SlotCode.Should().Be("A-12");
        res.PlateNumber.Should().Be("51A-99999");
        res.VehicleType.Should().Be("car4");
        res.IsHoldExpired(now).Should().BeFalse();
        res.IsHoldExpired(res.HoldExpiresAt.AddSeconds(1)).Should().BeTrue();
    }

    [Fact]
    public void MarkAsConfirmed_WhenPending_ShouldUpdateStatusAndConfirmedAt()
    {
        // Arrange
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-12",
            Guid.NewGuid(), "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);

        // Act
        res.MarkAsConfirmed();

        // Assert
        res.Status.Should().Be(ReservationStatus.Confirmed);
        res.ConfirmedAt.Should().NotBeNull();
        res.UpdatedAt.Should().NotBeNull();
    }

    [Fact]
    public void MarkAsCancelled_WhenPending_ShouldUpdateStatusAndCancelledAt()
    {
        // Arrange
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-12",
            Guid.NewGuid(), "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);

        // Act
        res.MarkAsCancelled();

        // Assert
        res.Status.Should().Be(ReservationStatus.Cancelled);
        res.CancelledAt.Should().NotBeNull();
        res.UpdatedAt.Should().NotBeNull();
    }

    [Fact]
    public void MarkAsExpired_WhenPending_ShouldUpdateStatusToExpired()
    {
        // Arrange
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-12",
            Guid.NewGuid(), "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);

        // Act
        res.MarkAsExpired();

        // Assert
        res.Status.Should().Be(ReservationStatus.Expired);
        res.UpdatedAt.Should().NotBeNull();
    }

    [Fact]
    public void TransitionMethods_WhenNotInPendingStatus_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-12",
            Guid.NewGuid(), "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);

        res.MarkAsCancelled();

        // Act & Assert
        var actConfirmed = () => res.MarkAsConfirmed();
        actConfirmed.Should().Throw<InvalidOperationException>();

        var actCancelled = () => res.MarkAsCancelled();
        actCancelled.Should().Throw<InvalidOperationException>();

        var actExpired = () => res.MarkAsExpired();
        actExpired.Should().Throw<InvalidOperationException>();
    }
}

