using FluentAssertions;
using SmartParking.Parking.Application.Features.Reservations.Commands.CreatePendingReservation;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Unit tests for CreatePendingReservationCommandValidator.
/// </summary>
public class CreatePendingReservationCommandValidatorTests
{
    private readonly CreatePendingReservationCommandValidator _validator = new();

    [Fact]
    public void Validate_WhenCommandIsValid_ShouldNotHaveAnyErrors()
    {
        // Arrange
        var command = new CreatePendingReservationCommand(
            UserId: Guid.NewGuid(),
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51A-99999",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddMinutes(5),
            EndTime: DateTime.UtcNow.AddHours(2)
        );

        // Act
        var result = _validator.Validate(command);

        // Assert
        result.IsValid.Should().BeTrue();
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_WhenRequiredFieldsAreEmpty_ShouldHaveValidationErrors()
    {
        // Arrange
        var command = new CreatePendingReservationCommand(
            UserId: Guid.Empty,
            ParkingLotId: Guid.Empty,
            SlotId: Guid.Empty,
            PlateNumber: "",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddMinutes(5),
            EndTime: DateTime.UtcNow.AddHours(2)
        );

        // Act
        var result = _validator.Validate(command);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreatePendingReservationCommand.UserId));
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreatePendingReservationCommand.ParkingLotId));
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreatePendingReservationCommand.SlotId));
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreatePendingReservationCommand.PlateNumber));
    }

    [Fact]
    public void Validate_WhenEndTimeBeforeOrEqualStartTime_ShouldFail()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var command = new CreatePendingReservationCommand(
            UserId: Guid.NewGuid(),
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51A-99999",
            VehicleType: "car4",
            StartTime: now.AddHours(2),
            EndTime: now.AddHours(1)
        );

        // Act
        var result = _validator.Validate(command);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreatePendingReservationCommand.EndTime));
    }

    [Fact]
    public void Validate_WhenStartTimeTooFarInPast_ShouldFail()
    {
        // Arrange
        var command = new CreatePendingReservationCommand(
            UserId: Guid.NewGuid(),
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51A-99999",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddMinutes(-15), // > 10 mins in past
            EndTime: DateTime.UtcNow.AddHours(1)
        );

        // Act
        var result = _validator.Validate(command);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreatePendingReservationCommand.StartTime));
    }
}

