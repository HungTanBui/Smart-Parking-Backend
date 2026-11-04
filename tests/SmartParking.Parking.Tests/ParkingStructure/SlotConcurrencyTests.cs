using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Slots.Commands.HoldSlot;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.ParkingStructure;

/// <summary>
/// Concurrency tests verifying anti-double-booking safeguards across multiple simultaneous booking requests.
/// </summary>
public class SlotConcurrencyTests
{
    /// <summary>
    /// Simulates two concurrent hold requests attempting to acquire the same slot.
    /// Exactly one request acquires the distributed lock and succeeds; the other is rejected with ConflictException.
    /// </summary>
    [Fact]
    public async Task ConcurrentHoldSlot_WhenTwoRequestsCompete_OnlyOneSucceedsAndOtherFailsWithConflict()
    {
        // Arrange
        var slotCode = "VIP-01";
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, slotCode, 1, 0, 0, 0, 0);

        var slotRepositoryMock = new Mock<IParkingSlotRepository>();
        slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ParkingSlot.Create(lotId, floorId, zoneId, slotCode, 1, 0, 0, 0, 0));
        slotRepositoryMock
            .Setup(r => r.CountByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        slotRepositoryMock
            .Setup(r => r.UpdateAsync(It.IsAny<ParkingSlot>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var unitOfWorkMock = new Mock<IUnitOfWork>();
        unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        // Thread-safe lock simulator mimicking Redis atomic LockTake
        var lockServiceMock = new Mock<IDistributedLockService>();
        var lockState = 0; // 0 = unlocked, 1 = locked

        lockServiceMock
            .Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan?>()))
            .Returns<string, TimeSpan?>((_, _) =>
            {
                if (Interlocked.CompareExchange(ref lockState, 1, 0) == 0)
                {
                    var handleMock = new Mock<IAsyncDisposable>();
                    handleMock
                        .Setup(h => h.DisposeAsync())
                        .Returns(() =>
                        {
                            Interlocked.Exchange(ref lockState, 0);
                            return ValueTask.CompletedTask;
                        });
                    return Task.FromResult<IAsyncDisposable?>(handleMock.Object);
                }

                return Task.FromResult<IAsyncDisposable?>(null);
            });

        var handler = new HoldSlotHandler(slotRepositoryMock.Object, unitOfWorkMock.Object, lockServiceMock.Object);

        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();

        var request1 = new HoldSlotCommand(slotCode, null, user1, "51A-11111");
        var request2 = new HoldSlotCommand(slotCode, null, user2, "51B-22222");

        // Act: Run both competing requests concurrently
        var task1 = Task.Run(async () =>
        {
            try
            {
                var res = await handler.Handle(request1, CancellationToken.None);
                return (Success: true, Result: (ParkingSlotDto?)res, Error: (Exception?)null);
            }
            catch (Exception ex)
            {
                return (Success: false, Result: (ParkingSlotDto?)null, Error: (Exception?)ex);
            }
        });

        var task2 = Task.Run(async () =>
        {
            try
            {
                var res = await handler.Handle(request2, CancellationToken.None);
                return (Success: true, Result: (ParkingSlotDto?)res, Error: (Exception?)null);
            }
            catch (Exception ex)
            {
                return (Success: false, Result: (ParkingSlotDto?)null, Error: (Exception?)ex);
            }
        });

        var results = await Task.WhenAll(task1, task2);

        // Assert: Exactly one succeeds and one fails with ConflictException
        var successfulCount = results.Count(r => r.Success);
        var failedCount = results.Count(r => !r.Success);

        successfulCount.Should().Be(1, "only one concurrent request should be allowed to hold the slot");
        failedCount.Should().Be(1, "the competing request must be rejected to prevent double-booking");

        var failedResult = results.First(r => !r.Success);
        failedResult.Error.Should().BeOfType<ConflictException>();
        var conflictEx = (ConflictException)failedResult.Error!;
        conflictEx.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_ALREADY_RESERVED);
    }

    /// <summary>
    /// Verifies that when Redis distributed locking is unavailable and two requests race into the database,
    /// optimistic concurrency detects the simultaneous modification and throws ConcurrencyException.
    /// </summary>
    [Fact]
    public async Task ConcurrentHoldSlot_WhenRedisDegraded_OptimisticConcurrencyRejectsSecondWrite()
    {
        // Arrange
        var slotCode = "OPT-01";
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, slotCode, 1, 0, 0, 0, 0);

        var slotRepositoryMock = new Mock<IParkingSlotRepository>();
        slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ParkingSlot.Create(lotId, floorId, zoneId, slotCode, 1, 0, 0, 0, 0));
        slotRepositoryMock
            .Setup(r => r.CountByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        slotRepositoryMock
            .Setup(r => r.UpdateAsync(It.IsAny<ParkingSlot>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var saveCallCount = 0;
        var unitOfWorkMock = new Mock<IUnitOfWork>();
        unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                var current = Interlocked.Increment(ref saveCallCount);
                if (current > 1)
                {
                    // Second concurrent write detects row version mismatch
                    throw new ConcurrencyException("Ô đỗ vừa được cập nhật bởi thao tác khác. Vui lòng thử lại.");
                }
                return Task.FromResult(1);
            });

        // Handler configured without distributed lock (null), simulating Redis outage
        var handler = new HoldSlotHandler(slotRepositoryMock.Object, unitOfWorkMock.Object, lockService: null);

        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();

        var request1 = new HoldSlotCommand(slotCode, null, user1, "51A-11111");
        var request2 = new HoldSlotCommand(slotCode, null, user2, "51B-22222");

        // Act: First request succeeds
        var res1 = await handler.Handle(request1, CancellationToken.None);
        res1.Should().NotBeNull();
        res1.Status.Should().Be(SlotStatus.Reserved);

        // Act: Second request tries to save concurrently and triggers ConcurrencyException
        var act2 = () => handler.Handle(request2, CancellationToken.None);

        // Assert
        await act2.Should().ThrowAsync<ConcurrencyException>();
    }
}
