using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Slots.Commands.HoldSlot;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Application.Commands;

/// <summary>
/// Unit tests for <see cref="HoldSlotHandler"/> verifying distributed locking, optimistic concurrency, and validation rules.
/// </summary>
public class HoldSlotHandlerTests
{
    private readonly Mock<IParkingSlotRepository> _slotRepositoryMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IDistributedLockService> _lockServiceMock;
    private readonly Mock<IAsyncDisposable> _lockHandleMock;
    private readonly HoldSlotHandler _handler;

    /// <summary>
    /// Initializes test dependencies and handler under test.
    /// </summary>
    public HoldSlotHandlerTests()
    {
        _slotRepositoryMock = new Mock<IParkingSlotRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _lockServiceMock = new Mock<IDistributedLockService>();
        _lockHandleMock = new Mock<IAsyncDisposable>();

        _lockServiceMock
            .Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync(_lockHandleMock.Object);

        _handler = new HoldSlotHandler(
            _slotRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _lockServiceMock.Object);
    }

    /// <summary>
    /// Verifies that an available slot is reserved for 15 minutes, acquires and disposes the lock, and records history.
    /// </summary>
    [Fact]
    public async Task Handle_WhenSlotAvailable_ShouldReserveSlotAndReturnDto()
    {
        // Arrange
        var slotCode = "A-01";
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var existingSlot = ParkingSlot.Create(lotId, floorId, zoneId, slotCode, 1, 0, 0, 0, 0);

        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        _slotRepositoryMock
            .Setup(r => r.CountByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _slotRepositoryMock
            .Setup(r => r.UpdateAsync(existingSlot, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new HoldSlotCommand(slotCode, null, userId, "51K-888.88");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.SlotCode.Should().Be("A-01");
        result.Status.Should().Be(SlotStatus.Reserved);
        result.ReservedByUserId.Should().Be(userId);
        result.CurrentPlateNumber.Should().Be("51K-888.88");
        result.ReservedUntil.Should().NotBeNull();
        result.ReservedUntil.Value.Should().BeAfter(DateTime.UtcNow.AddMinutes(14));

        existingSlot.Status.Should().Be(SlotStatus.Reserved);
        existingSlot.StatusHistories.Should().HaveCount(1);
        existingSlot.StatusHistories.First().ChangedReason.Should().Contain("15");

        _lockServiceMock.Verify(l => l.TryAcquireLockAsync($"lock:slot:{existingSlot.Id}", TimeSpan.FromSeconds(5)), Times.Once);
        _lockHandleMock.Verify(h => h.DisposeAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that when the distributed lock cannot be acquired, a ConflictException with SLOT_ALREADY_RESERVED code is thrown.
    /// </summary>
    [Fact]
    public async Task Handle_WhenDistributedLockAcquisitionFails_ShouldThrowConflictExceptionWithErrorCode()
    {
        // Arrange
        var slotCode = "A-01";
        var existingSlot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotCode, 1, 0, 0, 0, 0);

        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        _slotRepositoryMock
            .Setup(r => r.CountByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _lockServiceMock
            .Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((IAsyncDisposable?)null);

        var command = new HoldSlotCommand(slotCode, null, Guid.NewGuid(), "51K-888.88");

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_ALREADY_RESERVED);

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        _lockHandleMock.Verify(h => h.DisposeAsync(), Times.Never);
    }

    /// <summary>
    /// Verifies that when the slot is already occupied or reserved, a ConflictException with SLOT_ALREADY_RESERVED code is thrown.
    /// </summary>
    [Theory]
    [InlineData(SlotStatus.Occupied)]
    [InlineData(SlotStatus.Reserved)]
    public async Task Handle_WhenSlotAlreadyInUse_ShouldThrowConflictExceptionWithErrorCode(SlotStatus currentStatus)
    {
        // Arrange
        var slotCode = "A-01";
        var existingSlot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotCode, 1, 0, 0, 0, 0);
        existingSlot.UpdateStatus(currentStatus, "51B-12345", Guid.NewGuid(), DateTime.UtcNow.AddMinutes(30));

        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        _slotRepositoryMock
            .Setup(r => r.CountByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new HoldSlotCommand(slotCode, null, Guid.NewGuid(), "51K-888.88");

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_ALREADY_RESERVED);

        // Lock must still be safely disposed in finally block
        _lockHandleMock.Verify(h => h.DisposeAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that requesting a non-existent slot throws KeyNotFoundException.
    /// </summary>
    [Fact]
    public async Task Handle_WhenSlotNotFound_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync("NON-EXISTENT", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSlot?)null);

        var command = new HoldSlotCommand("NON-EXISTENT", null, Guid.NewGuid());

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>()
            .WithMessage(ParkingLotMessages.SlotNotFound);

        _lockServiceMock.Verify(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan?>()), Times.Never);
    }

    /// <summary>
    /// Verifies that if the slot's floor is undergoing maintenance, booking is rejected.
    /// </summary>
    [Fact]
    public async Task Handle_WhenFloorUnderMaintenance_ShouldThrowConflictException()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var existingSlot = ParkingSlot.Create(lotId, floorId, zoneId, "B-02", 2, 0, 0, 0, 0);

        var floor = ParkingFloor.Create(lotId, 1, "Tầng 1", "T1", "B", 0.0f);
        floor.ChangeStatus(FloorStatus.Maintenance, "Bảo trì định kỳ", Guid.NewGuid());
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Floor))?.SetValue(existingSlot, floor);

        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync("B-02", It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        _slotRepositoryMock
            .Setup(r => r.CountByCodeAsync("B-02", It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new HoldSlotCommand("B-02", null, Guid.NewGuid());

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Message.Should().Contain(floor.Name);
        _lockHandleMock.Verify(h => h.DisposeAsync(), Times.Once);
    }

    /// <summary>
    /// Verifies that when an optimistic concurrency conflict occurs during SaveChangesAsync, ConcurrencyException is propagated.
    /// </summary>
    [Fact]
    public async Task Handle_WhenUnitOfWorkThrowsConcurrencyException_ShouldPropagateExceptionAndReleaseLock()
    {
        // Arrange
        var slotCode = "A-01";
        var existingSlot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotCode, 1, 0, 0, 0, 0);

        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        _slotRepositoryMock
            .Setup(r => r.CountByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyException("Ô đỗ vừa được cập nhật bởi thao tác khác. Vui lòng thử lại."));

        var command = new HoldSlotCommand(slotCode, null, Guid.NewGuid(), "51K-888.88");

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ConcurrencyException>();
        _lockHandleMock.Verify(h => h.DisposeAsync(), Times.Once);
    }

    /// <summary>
    /// Verifies that if lockService is null (graceful degradation), optimistic concurrency still handles the reservation.
    /// </summary>
    [Fact]
    public async Task Handle_WhenLockServiceIsNull_ShouldStillSucceedWithOptimisticConcurrency()
    {
        // Arrange
        var handlerWithoutLock = new HoldSlotHandler(_slotRepositoryMock.Object, _unitOfWorkMock.Object, lockService: null);
        var slotCode = "A-05";
        var existingSlot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotCode, 5, 0, 0, 0, 0);

        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        _slotRepositoryMock
            .Setup(r => r.CountByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new HoldSlotCommand(slotCode, null, Guid.NewGuid());

        // Act
        var result = await handlerWithoutLock.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be(SlotStatus.Reserved);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}

