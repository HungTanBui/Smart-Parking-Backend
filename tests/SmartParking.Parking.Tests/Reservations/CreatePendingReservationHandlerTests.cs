using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using System.Reflection;
using Xunit;

using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Unit tests for CreatePendingReservationCommandHandler covering business rules, anti-race conditions, and 100% pricing.
/// </summary>
public class CreatePendingReservationHandlerTests
{
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<ILotPricingRepository> _pricingRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly CreatePendingReservationCommandHandler _handler;

    public CreatePendingReservationHandlerTests()
    {
        _handler = new CreatePendingReservationCommandHandler(
            _reservationRepoMock.Object,
            _slotRepoMock.Object,
            _pricingRepoMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValid_ShouldReserveSlotAndCreateReservation()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A-01", 1, 0, 0, 0, 0);

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotRepoMock
            .Setup(r => r.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var termsWithoutOvernight = PricingTerms.Default with { OvernightFee = 0 };
        var policy = LotPricingPolicy.Create(lotId, 1, now, null, termsWithoutOvernight);
        _pricingRepoMock
            .Setup(r => r.GetEffectiveAsync(lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(policy);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new CreatePendingReservationCommand(
            UserId: userId,
            ParkingLotId: lotId,
            SlotId: slotId,
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: now.AddMinutes(5),
            EndTime: now.AddMinutes(65)
        );

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.ReservationCode.Should().StartWith("RES-");
        result.SlotCode.Should().Be("A-01");
        result.PlateNumber.Should().Be("51A-12345");
        result.Status.Should().Be("Pending");
        result.TotalAmount.Should().Be(30_000L); // 1 hour is within first block of 90 minutes
        result.RemainingHoldSeconds.Should().BeInRange(880, 900);

        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedByUserId.Should().Be(userId);
        slot.CurrentPlateNumber.Should().Be("51A-12345");
        slot.ReservedUntil.Should().BeAfter(now.AddMinutes(14));

        _notificationsMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.UserId == userId && m.Category == "Booking" && !m.SendEmail
                && m.DedupKey == $"reservation:{result.Id}:created" && !m.Body.Contains("51A") && m.Body.Contains("**15 phút**")
                && m.LinkUrl == "/booking?tab=history"),
            It.IsAny<CancellationToken>()), Times.Once);
        _slotRepoMock.Verify(s => s.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _reservationRepoMock.Verify(r => r.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenUserHasActivePendingReservation_ShouldThrowBusinessRuleExceptionWithErrorCode()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var command = new CreatePendingReservationCommand(
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(1),
            EndTime: DateTime.UtcNow.AddHours(2)
        );

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_ACTIVE_RESERVATION_EXISTS);
    }

    [Fact]
    public async Task Handle_WhenSlotNotFound_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var command = new CreatePendingReservationCommand(
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: slotId,
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(1),
            EndTime: DateTime.UtcNow.AddHours(2)
        );

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotRepoMock
            .Setup(r => r.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSlot?)null);

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_WhenSlotBelongsToDifferentLot_ShouldThrowBusinessRuleException()
    {
        // Arrange
        var requestLotId = Guid.NewGuid();
        var slotLotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var slot = ParkingSlot.Create(slotLotId, Guid.NewGuid(), Guid.NewGuid(), "A-01", 1, 0, 0, 0, 0);

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotRepoMock
            .Setup(r => r.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var command = new CreatePendingReservationCommand(
            UserId: userId,
            ParkingLotId: requestLotId,
            SlotId: slotId,
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(1),
            EndTime: DateTime.UtcNow.AddHours(2)
        );

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_BAD_REQUEST);
    }

    [Fact]
    public async Task Handle_WhenSlotInactive_ShouldThrowBusinessRuleException()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var slot = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A-01", 1, 0, 0, 0, 0);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.IsActive))!.SetValue(slot, false);

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotRepoMock
            .Setup(r => r.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var command = new CreatePendingReservationCommand(
            UserId: userId,
            ParkingLotId: lotId,
            SlotId: slotId,
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(1),
            EndTime: DateTime.UtcNow.AddHours(2)
        );

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
    }

    [Fact]
    public async Task Handle_WhenFloorUnderMaintenance_ShouldThrowBusinessRuleException()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var slot = ParkingSlot.Create(lotId, floorId, Guid.NewGuid(), "A-01", 1, 0, 0, 0, 0);
        var floor = ParkingFloor.Create(lotId, 1, "Floor 1", "F1", "F1", 0f);
        floor.ChangeStatus(FloorStatus.Maintenance, "Routine Maintenance", Guid.NewGuid());
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Floor))!.SetValue(slot, floor);

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotRepoMock
            .Setup(r => r.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var command = new CreatePendingReservationCommand(
            UserId: userId,
            ParkingLotId: lotId,
            SlotId: slotId,
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(1),
            EndTime: DateTime.UtcNow.AddHours(2)
        );

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
    }

    [Fact]
    public async Task Handle_WhenSlotAlreadyOccupiedOrHeld_ShouldThrowBusinessRuleException()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        // Slot is already occupied
        var slot = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A-01", 1, 0, 0, 0, 0);
        slot.UpdateStatus(SlotStatus.Occupied, "29A-11111");

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotRepoMock
            .Setup(r => r.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var command = new CreatePendingReservationCommand(
            UserId: userId,
            ParkingLotId: lotId,
            SlotId: slotId,
            PlateNumber: "51A-12345",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddMinutes(5),
            EndTime: DateTime.UtcNow.AddHours(2)
        );

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
    }
}

