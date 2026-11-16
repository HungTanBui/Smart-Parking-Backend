// Bug: B-04 / F6
// Expected: creating a reservation with a plate that is not registered to the signed-in user is rejected.
// Fix at:  src/Services/Booking/SmartParking.Booking.Application/Features/Reservations/Commands/CreatePendingReservation/CreatePendingReservationCommandValidator.cs
//          (~line 25-27: plate is only checked for non-empty and length; no ownership check, vehicle.proto already exists in Shared.Grpc)
// Owner:   Trần Đình Quốc Hưng
// Assumption: the fix injects an ownership dependency into the validator (the brief names the validator). The test builds the
//          validator through its constructor with auto-mocked dependencies whose default answer is "not owned / not found",
//          so it is green for any dependency shape. If the owner puts the check in the handler instead, this test must be
//          re-pointed there.
using FluentAssertions;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "B-04")]
public class B04_PlateOwnershipTests
{
    [Fact]
    public async Task Validate_WhenPlateIsNotOwnedByUser_ShouldFail()
    {
        // Arrange
        var validator = new RefundProbe().Build<CreatePendingReservationCommandValidator>();
        var command = new CreatePendingReservationCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "99Z-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3));

        // Act
        var result = await validator.ValidateAsync(command);

        // Assert
        result.IsValid.Should().BeFalse(
            "B-04/F6: the validator accepts a plate the user never registered (no ownership check), so anyone can book for any plate");
    }
}
