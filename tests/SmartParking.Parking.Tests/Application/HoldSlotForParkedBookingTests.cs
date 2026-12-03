using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Application;

public class HoldSlotForParkedBookingTests
{
    private readonly Mock<IParkingSlotRepository> _slots = new();
    private readonly ParkingSlot _slot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false);

    public HoldSlotForParkedBookingTests()
    {
        _slots.Setup(r => r.GetByIdAsync(_slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_slot);
    }

    private Task<HoldSlotCommandResult> Hold(string plate) =>
        new HoldSlotCommandHandler(_slots.Object).Handle(
            new HoldSlotCommand(_slot.Id, Guid.NewGuid(), plate, DateTime.UtcNow.AddHours(2)), CancellationToken.None);

    [Fact]
    public async Task Handle_WhenTheBookedCarIsAlreadyInTheSlot_ShouldReportHeldWithoutChangingIt()
    {
        // Arrange: checked in early with the booking's plate (written with different separators)
        _slot.UpdateStatus(SlotStatus.Occupied, "51H-123.45");

        // Act
        var result = await Hold("51H12345");

        // Assert
        result.Success.Should().BeTrue("Booking would otherwise move a parked booking to another slot");
        _slot.Status.Should().Be(SlotStatus.Occupied);
    }

    [Fact]
    public async Task Handle_WhenAnotherCarIsInTheSlot_ShouldRefuse()
    {
        // Arrange
        _slot.UpdateStatus(SlotStatus.Occupied, "30A-999.99");

        // Act
        var result = await Hold("51H12345");

        // Assert
        result.Success.Should().BeFalse();
    }
}
