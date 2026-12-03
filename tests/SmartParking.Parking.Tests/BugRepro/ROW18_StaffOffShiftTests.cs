// Bug: report row 18 / STF-02 (S3)
// Expected: "staff on duty at this lot" means an active lot assignment AND a shift covering now, so an off-shift
//           staff member can neither read a lot's bookings nor check vehicles in.
// Assumption (60%, based on the 15/11 staff lane finding; the Owner has not ruled on off-shift access yet).
// Fix at:  src/Services/Parking/SmartParking.Parking.Application/Features/Grpc/ParkingLotGrpcUseCases.cs:308-324
//          (CheckStaffLotAssignmentForGrpcHandler only reads active assignments).
// Owner:   Cao Đức Phát (caoducphat, commit 70dbd6c)
// Not covered: FE "Loại vé = Đặt trước" field on /check-in-out is display-only (not sent to BE) - see handoff.
using FluentAssertions;
using SmartParking.Parking.Application.Features.Grpc;
using Xunit;

namespace SmartParking.Parking.Tests.BugRepro;

public class ROW18_StaffOffShiftTests
{
    [Fact]
    public void CheckStaffLotAssignment_WhenStaffIsOffShift_ShouldConsultTheShiftSchedule()
    {
        // Arrange
        var ctorParams = typeof(CheckStaffLotAssignmentForGrpcHandler).GetConstructors()
            .SelectMany(c => c.GetParameters())
            .Select(p => p.ParameterType.Name)
            .ToList();

        // Act
        var usesShifts = ctorParams.Any(n => n.Contains("Shift", StringComparison.OrdinalIgnoreCase)
                                          || n.Contains("Attendance", StringComparison.OrdinalIgnoreCase)
                                          || n.Contains("Workforce", StringComparison.OrdinalIgnoreCase));

        // Assert
        usesShifts.Should().BeTrue(
            "ROW18: the on-duty check depends only on [{0}], so staff outside their shift still pass",
            string.Join(", ", ctorParams));
    }
}
