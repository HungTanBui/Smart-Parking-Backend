using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Security;

/// <summary>
/// M31: taking a staff member off a lot also takes them off the lot's upcoming shifts. Shifts live in the Workforce
/// service now, so Parking's part is to end the assignment and ask Workforce to release the person; the shift removal
/// itself and the clock-in/out refusal are covered in SmartParking.Workforce.Tests (StaffDutyTests).
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class StaffDutyApiTests : ParkingApiTestBase
{
    public StaffDutyApiTests(ParkingApiFactory factory) : base(factory) { }

    private sealed record Scenario(TestUser Manager, ParkingLotData Lot, TestUser Staff);

    /// <summary>
    /// Creates a manager with a lot and puts a new staff member on duty there.
    /// </summary>
    /// <returns>The manager, the lot and the staff member.</returns>
    private async Task<Scenario> StaffOnDutyAsync()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager, $"Bãi ca trực {Tag()}");
        var staff = NewUser("Staff");
        Factory.StaffDirectory.Add(staff.UserId, $"Nhân viên {Tag()}");
        var assign = await PostAsync<object>($"{ManagerBase}/{lot.Id}/staff", new { staffUserId = staff.UserId }, manager);
        assign.Status.Should().Be(HttpStatusCode.Created, assign.Body);
        return new Scenario(manager, lot, staff);
    }

    /// <summary>
    /// Takes the scenario's staff member off the lot.
    /// </summary>
    /// <param name="s">The scenario.</param>
    /// <returns>The API result.</returns>
    private Task<ApiResult<object>> UnassignAsync(Scenario s) =>
        DeleteAsync<object>($"{ManagerBase}/{s.Lot.Id}/staff/{s.Staff.UserId}", s.Manager);

    /// <summary>
    /// Tells whether the staff member still has an active assignment at the lot.
    /// </summary>
    /// <param name="s">The scenario.</param>
    /// <returns>True when still on duty.</returns>
    private Task<bool> StillOnDutyAsync(Scenario s) =>
        Factory.WithDbAsync(db => db.StaffAssignments.AnyAsync(a =>
            a.StaffUserId == s.Staff.UserId && a.ParkingLotId == s.Lot.Id && a.IsActive));

    [Fact]
    public async Task Unassign_AsksWorkforceToReleaseTheStaffFromThatLot()
    {
        var s = await StaffOnDutyAsync();

        var result = await UnassignAsync(s);

        result.Status.Should().Be(HttpStatusCode.NoContent, result.Body);
        (await StillOnDutyAsync(s)).Should().BeFalse();
        Factory.Workforce.Releases.Should().ContainSingle(r => r.StaffUserId == s.Staff.UserId)
            .Which.LotId.Should().Be(s.Lot.Id);
    }

    [Fact]
    public async Task Unassign_WhenWorkforceIsDown_StillTakesTheStaffOffTheLot()
    {
        var s = await StaffOnDutyAsync();
        Factory.Workforce.Unavailable = true;
        try
        {
            var result = await UnassignAsync(s);

            result.Status.Should().Be(HttpStatusCode.NoContent, result.Body);
            (await StillOnDutyAsync(s)).Should().BeFalse();
            Factory.Workforce.Releases.Should().NotContain(r => r.StaffUserId == s.Staff.UserId);
        }
        finally
        {
            Factory.Workforce.Unavailable = false;
        }
    }

    [Fact]
    public async Task Unassign_SomeoneNotOnTheLot_Is404_AndWorkforceIsNotCalled()
    {
        var s = await StaffOnDutyAsync();
        var stranger = Guid.NewGuid();

        var result = await DeleteAsync<object>($"{ManagerBase}/{s.Lot.Id}/staff/{stranger}", s.Manager);

        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
        Factory.Workforce.Releases.Should().NotContain(r => r.StaffUserId == stranger);
    }
}
