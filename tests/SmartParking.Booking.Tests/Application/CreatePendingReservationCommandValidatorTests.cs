using FluentAssertions;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using Xunit;

namespace SmartParking.Booking.Tests.Application;

public class CreatePendingReservationCommandValidatorTests
{
    private readonly CreatePendingReservationCommandValidator _validator = new(new OwnsEveryPlate());

    [Fact]
    public async Task Validate_WhenCommandIsValid_ShouldPass()
    {
        var command = new CreatePendingReservationCommand(
            UserId: Guid.NewGuid(),
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51A-99999",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddMinutes(5),
            EndTime: DateTime.UtcNow.AddHours(2));

        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Validate_WhenUserIdEmpty_ShouldFail()
    {
        var command = new CreatePendingReservationCommand(
            UserId: Guid.Empty,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51A-99999",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddMinutes(5),
            EndTime: DateTime.UtcNow.AddHours(2));

        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "UserId");
    }

    [Fact]
    public async Task Validate_WhenEndTimeBeforeStartTime_ShouldFail()
    {
        var command = new CreatePendingReservationCommand(
            UserId: Guid.NewGuid(),
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51A-99999",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(2),
            EndTime: DateTime.UtcNow.AddHours(1));

        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "EndTime");
    }
}

/// <summary>Vehicle lookup that owns every plate, so validator tests isolate the rule under test.</summary>
internal sealed class OwnsEveryPlate : SmartParking.Booking.Application.Interfaces.IVehicleOwnershipClient
{
    public Task<bool> IsPlateOwnedByAsync(Guid userId, string plateNumber, CancellationToken cancellationToken = default) => Task.FromResult(true);
}
