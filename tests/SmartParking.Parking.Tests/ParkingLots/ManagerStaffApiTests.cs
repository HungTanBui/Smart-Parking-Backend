using System.Net;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.ParkingLots;

public record LotStaffMemberData(Guid StaffUserId, string? FullName, string? PhoneNumber, bool IsActive, DateTime AssignedFrom, string? Note);

public record LotStaffData(Guid LotId, List<LotStaffMemberData> Staff, bool DirectoryAvailable);

/// <summary>
/// Manager staff view: GET /api/v1/manager/parking-lots/{lotId}/staff lists the staff on duty at one of the
/// manager's own lots (read-only), with names from Identity (faked here).
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ManagerStaffApiTests : ParkingApiTestBase
{
    public ManagerStaffApiTests(ParkingApiFactory factory) : base(factory) { }

    private static string StaffUrl(Guid lotId) => $"{ManagerBase}/{lotId}/staff";

    /// <summary>Puts a staff member on duty at the lot, the way the staff assignment API stores it.</summary>
    private async Task<StaffAssignment> AssignAsync(Guid lotId, Guid staffUserId, string? note = null, DateTimeOffset? from = null, bool ended = false)
    {
        var assignment = StaffAssignment.Create(staffUserId, lotId, Guid.NewGuid(), note, from);
        if (ended) assignment.Deactivate(DateTimeOffset.UtcNow, "Hết ca");
        return await Factory.WithDbAsync(async db =>
        {
            db.StaffAssignments.Add(assignment);
            await db.SaveChangesAsync();
            return assignment;
        });
    }

    [Fact]
    public async Task Owner_SeesTheStaffOnDuty_WithNameAndPhone_SortedByName()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var binh = Guid.NewGuid();
        var an = Guid.NewGuid();
        Factory.StaffDirectory.Add(binh, "Trần Bình", "0900000003");
        Factory.StaffDirectory.Add(an, "Nguyễn An", "0900000002");
        var since = new DateTimeOffset(2026, 10, 28, 4, 26, 33, TimeSpan.Zero);
        await AssignAsync(lot.Id, binh, "Ca chiều");
        await AssignAsync(lot.Id, an, "Ca sáng", since);

        var result = await GetAsync<LotStaffData>(StaffUrl(lot.Id), manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.LotId.Should().Be(lot.Id);
        result.Data.DirectoryAvailable.Should().BeTrue();
        result.Data.Staff.Select(s => s.FullName).Should().Equal("Nguyễn An", "Trần Bình");
        var first = result.Data.Staff[0];
        first.Should().BeEquivalentTo(new { StaffUserId = an, PhoneNumber = "0900000002", IsActive = true, Note = "Ca sáng" });
        first.AssignedFrom.Should().Be(since.UtcDateTime);
        result.Body.Should().Contain("\"assignedFrom\":\"2026-10-28T04:26:33.000Z\"", "times are UTC with a Z");
        result.Body.Should().NotContain("email", "the manager only needs the name and phone");
    }

    [Fact]
    public async Task OnlyActiveAssignmentsOfThisLot_AreListed()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var otherLot = await CreateOkAsync(manager);
        var onDuty = Guid.NewGuid();
        var finished = Guid.NewGuid();
        var elsewhere = Guid.NewGuid();
        Factory.StaffDirectory.Add(onDuty, "Đang trực");
        Factory.StaffDirectory.Add(finished, "Đã nghỉ");
        Factory.StaffDirectory.Add(elsewhere, "Bãi khác");
        await AssignAsync(lot.Id, onDuty);
        await AssignAsync(lot.Id, finished, ended: true);
        await AssignAsync(otherLot.Id, elsewhere);

        var result = await GetAsync<LotStaffData>(StaffUrl(lot.Id), manager);

        result.Data!.Staff.Select(s => s.StaffUserId).Should().Equal(onDuty);
    }

    [Fact]
    public async Task LotWithoutStaff_ReturnsAnEmptyList()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var result = await GetAsync<LotStaffData>(StaffUrl(lot.Id), manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Staff.Should().BeEmpty();
        result.Data.DirectoryAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task IdentityDown_StillListsTheStaff_WithoutNames()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = Guid.NewGuid();
        Factory.StaffDirectory.MakeUnreachableFor(staff);
        await AssignAsync(lot.Id, staff);

        var result = await GetAsync<LotStaffData>(StaffUrl(lot.Id), manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.DirectoryAvailable.Should().BeFalse();
        result.Data.Staff.Should().ContainSingle(s => s.StaffUserId == staff && s.FullName == null && s.PhoneNumber == null);
    }

    [Fact]
    public async Task LockedAccount_IsShownAsInactive_AndUnknownIdsHaveNoName()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var locked = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        Factory.StaffDirectory.Add(locked, "Bị khoá", isActive: false);
        await AssignAsync(lot.Id, locked);
        await AssignAsync(lot.Id, unknown);

        var result = await GetAsync<LotStaffData>(StaffUrl(lot.Id), manager);

        result.Data!.DirectoryAvailable.Should().BeTrue();
        result.Data.Staff.Select(s => s.FullName).Should().Equal("Bị khoá", null);
        result.Data.Staff[0].IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task OtherManagersLot_Is404_AndOtherRoles_AreRefused()
    {
        var owner = NewManager();
        var lot = await CreateOkAsync(owner);
        var staff = Guid.NewGuid();
        Factory.StaffDirectory.Add(staff, "Không được lộ");
        await AssignAsync(lot.Id, staff);

        var otherManager = await GetAsync<LotStaffData>(StaffUrl(lot.Id), NewManager());
        otherManager.Status.Should().Be(HttpStatusCode.NotFound);
        otherManager.Body.Should().NotContain("Không được lộ");

        (await GetAsync<LotStaffData>(StaffUrl(Guid.NewGuid()), owner)).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<LotStaffData>(StaffUrl(lot.Id), NewAdmin())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync<LotStaffData>(StaffUrl(lot.Id), NewUser("Staff"))).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync<LotStaffData>(StaffUrl(lot.Id), NewUser())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync(StaffUrl(lot.Id))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
