using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.ParkingLots;

public record AvailableStaffData(Guid StaffUserId, string FullName, string? PhoneNumber);

/// <summary>
/// Manager staff assignment: the lot owner assigns, re-notes and unassigns staff at their own lots
/// (/api/v1/manager/parking-lots/{lotId}/staff) and lists the staff free to assign (/api/v1/manager/staff/available).
/// One staff member = one lot. Identity is faked by <see cref="FakeStaffDirectory"/>.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ManagerStaffAssignmentApiTests : ParkingApiTestBase
{
    private const string AvailableUrl = "/api/v1/manager/staff/available";

    public ManagerStaffAssignmentApiTests(ParkingApiFactory factory) : base(factory) { }

    private static string StaffUrl(Guid lotId) => $"{ManagerBase}/{lotId}/staff";
    private static string MemberUrl(Guid lotId, Guid staffUserId) => $"{ManagerBase}/{lotId}/staff/{staffUserId}";

    private Guid NewStaff(string name, string? phone = null, bool isActive = true, string role = "Staff")
    {
        var id = Guid.NewGuid();
        Factory.StaffDirectory.Add(id, name, phone, isActive, role);
        return id;
    }

    private Task<ApiResult<LotStaffMemberData>> AssignAsync(Guid lotId, Guid staffUserId, TestUser manager, string? note = null) =>
        PostAsync<LotStaffMemberData>(StaffUrl(lotId), new { staffUserId, note }, manager);

    private Task<int> ActiveCountAsync(Guid staffUserId) =>
        Factory.WithDbAsync(db => db.StaffAssignments.CountAsync(a => a.StaffUserId == staffUserId && a.IsActive));

    [Fact]
    public async Task Assign_PutsTheStaffOnDuty_AndTakesThemOffTheAvailableList()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewStaff($"Nhân viên {Tag()}", "0900000011");

        var before = await GetAsync<List<AvailableStaffData>>(AvailableUrl, manager);
        before.Status.Should().Be(HttpStatusCode.OK, before.Body);
        before.Data!.Should().ContainSingle(s => s.StaffUserId == staff).Which.PhoneNumber.Should().Be("0900000011");
        before.Body.Should().NotContain("email");

        var result = await AssignAsync(lot.Id, staff, manager, "  Ca sáng 6h–14h  ");

        result.Status.Should().Be(HttpStatusCode.Created, result.Body);
        result.Data!.Should().BeEquivalentTo(new { StaffUserId = staff, PhoneNumber = "0900000011", IsActive = true, Note = "Ca sáng 6h–14h" });
        result.Body.Should().MatchRegex("\"assignedFrom\":\"[^\"]+Z\"");

        var onLot = await GetAsync<LotStaffData>(StaffUrl(lot.Id), manager);
        onLot.Data!.Staff.Should().ContainSingle(s => s.StaffUserId == staff);
        (await GetAsync<List<AvailableStaffData>>(AvailableUrl, manager)).Data!.Should().NotContain(s => s.StaffUserId == staff);

        var saved = await Factory.WithDbAsync(db => db.StaffAssignments.SingleAsync(a => a.StaffUserId == staff));
        saved.AssignedBy.Should().Be(manager.UserId);
        saved.ParkingLotId.Should().Be(lot.Id);
    }

    [Fact]
    public async Task Assign_SomeoneOnDutyAtAnyLot_Is400_EvenAtTheirOwnersOtherLot()
    {
        var owner = NewManager();
        var otherOwner = NewManager();
        var ownersLot = await CreateOkAsync(owner);
        var ownersSecondLot = await CreateOkAsync(owner);
        var otherLot = await CreateOkAsync(otherOwner);
        var staff = NewStaff($"Đã có bãi {Tag()}");
        (await AssignAsync(otherLot.Id, staff, otherOwner)).Status.Should().Be(HttpStatusCode.Created);

        var taken = await AssignAsync(ownersLot.Id, staff, owner);
        taken.Status.Should().Be(HttpStatusCode.BadRequest, taken.Body);

        taken.Body.Should().Contain("STAFF_ALREADY_ASSIGNED");

        taken.Message.Should().Contain("đang trực ở một bãi khác");

        var mine = NewStaff($"Của tôi {Tag()}");
        (await AssignAsync(ownersLot.Id, mine, owner)).Status.Should().Be(HttpStatusCode.Created);
        (await AssignAsync(ownersSecondLot.Id, mine, owner)).Status.Should().Be(HttpStatusCode.BadRequest, "one staff member = one lot");
        (await AssignAsync(ownersLot.Id, mine, owner)).Status.Should().Be(HttpStatusCode.BadRequest);

        (await ActiveCountAsync(staff)).Should().Be(1);
        (await ActiveCountAsync(mine)).Should().Be(1);
    }

    [Fact]
    public async Task Assign_TheSamePersonAtTwoLotsAtOnce_OnlyOneWins()
    {
        var first = NewManager();
        var second = NewManager();
        var lotA = await CreateOkAsync(first);
        var lotB = await CreateOkAsync(second);
        var staff = NewStaff($"Tranh nhau {Tag()}");

        var results = await Task.WhenAll(AssignAsync(lotA.Id, staff, first), AssignAsync(lotB.Id, staff, second));

        results.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.Created, HttpStatusCode.BadRequest]);
        (await ActiveCountAsync(staff)).Should().Be(1);
    }

    [Fact]
    public async Task Assign_AnAccountThatIsNotAnActiveStaff_Is400()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var locked = NewStaff($"Bị khoá {Tag()}", isActive: false);
        var customer = NewStaff($"Khách {Tag()}", role: "User");
        var otherManager = NewStaff($"Chủ bãi {Tag()}", role: "Manager");

        foreach (var id in new[] { locked, customer, otherManager, Guid.NewGuid() })
        {
            var result = await AssignAsync(lot.Id, id, manager);
            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.Body.Should().Contain("STAFF_NOT_ELIGIBLE");
            (await ActiveCountAsync(id)).Should().Be(0);
        }

        var available = await GetAsync<List<AvailableStaffData>>(AvailableUrl, manager);
        available.Data!.Select(s => s.StaffUserId).Should().NotContain([locked, customer, otherManager]);
    }

    [Fact]
    public async Task Assign_ChecksTheBody()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        var noStaff = await PostAsync<LotStaffMemberData>(StaffUrl(lot.Id), new { staffUserId = Guid.Empty }, manager);
        noStaff.Status.Should().Be(HttpStatusCode.BadRequest, noStaff.Body);
        noStaff.Errors!.Should().ContainKey("staffUserId");

        var staff = NewStaff($"Ghi chú dài {Tag()}");
        var longNote = await AssignAsync(lot.Id, staff, manager, new string('x', 501));
        longNote.Status.Should().Be(HttpStatusCode.BadRequest, longNote.Body);
        longNote.Errors!.Should().ContainKey("note");
        (await ActiveCountAsync(staff)).Should().Be(0);
    }

    [Fact]
    public async Task IdentityDown_Is500_AndNothingIsSaved()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewStaff($"Không liên lạc được {Tag()}");
        Factory.StaffDirectory.MakeUnreachableFor(staff);

        var assign = await AssignAsync(lot.Id, staff, manager);
        assign.Status.Should().Be(HttpStatusCode.InternalServerError, assign.Body);
        assign.Message.Should().Be("Chưa tải được thông tin nhân viên. Vui lòng thử lại sau.");
        (await ActiveCountAsync(staff)).Should().Be(0);

        Factory.StaffDirectory.ListUnavailable = true;
        try
        {
            (await GetAsync<List<AvailableStaffData>>(AvailableUrl, manager)).Status.Should().Be(HttpStatusCode.InternalServerError);
        }
        finally
        {
            Factory.StaffDirectory.ListUnavailable = false;
        }
    }

    [Fact]
    public async Task UpdateNote_ChangesTheNote_OnlyForStaffOnDutyAtThisLot()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var otherLot = await CreateOkAsync(manager);
        var staff = NewStaff($"Đổi ca {Tag()}", "0900000012");
        await AssignAsync(lot.Id, staff, manager, "Ca sáng");

        var changed = await PatchAsync<LotStaffMemberData>(MemberUrl(lot.Id, staff), new { note = "Ca chiều 14h–22h" }, manager);
        changed.Status.Should().Be(HttpStatusCode.OK, changed.Body);
        changed.Data!.Should().BeEquivalentTo(new { StaffUserId = staff, Note = "Ca chiều 14h–22h", PhoneNumber = "0900000012" });

        var cleared = await PatchAsync<LotStaffMemberData>(MemberUrl(lot.Id, staff), new { note = "   " }, manager);
        cleared.Data!.Note.Should().BeNull();

        (await PatchAsync<LotStaffMemberData>(MemberUrl(otherLot.Id, staff), new { note = "x" }, manager))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await PatchAsync<LotStaffMemberData>(MemberUrl(lot.Id, staff), new { note = new string('x', 501) }, manager))
            .Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Unassign_EndsTheAssignment_KeepsTheHistory_AndFreesThePerson()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewStaff($"Nghỉ {Tag()}");
        await AssignAsync(lot.Id, staff, manager, "Ca sáng");

        var removed = await DeleteAsync<object>(MemberUrl(lot.Id, staff), manager);
        removed.Status.Should().Be(HttpStatusCode.NoContent, removed.Body);

        var history = await Factory.WithDbAsync(db => db.StaffAssignments.SingleAsync(a => a.StaffUserId == staff));
        history.IsActive.Should().BeFalse();
        history.AssignedTo.Should().NotBeNull();
        history.Note.Should().Be("Ca sáng", "the shift note is history too");

        (await GetAsync<LotStaffData>(StaffUrl(lot.Id), manager)).Data!.Staff.Should().NotContain(s => s.StaffUserId == staff);
        (await GetAsync<List<AvailableStaffData>>(AvailableUrl, manager)).Data!.Should().Contain(s => s.StaffUserId == staff);
        (await DeleteAsync<object>(MemberUrl(lot.Id, staff), manager)).Status.Should().Be(HttpStatusCode.NotFound);
        (await AssignAsync(lot.Id, staff, manager)).Status.Should().Be(HttpStatusCode.Created, "a freed person can be assigned again");
    }

    [Fact]
    public async Task AnotherManagersLot_Is404_AndNothingChanges()
    {
        var owner = NewManager();
        var intruder = NewManager();
        var lot = await CreateOkAsync(owner);
        var onDuty = NewStaff($"Đang trực {Tag()}");
        await AssignAsync(lot.Id, onDuty, owner, "Ca sáng");
        var free = NewStaff($"Rảnh {Tag()}");

        (await AssignAsync(lot.Id, free, intruder)).Status.Should().Be(HttpStatusCode.NotFound);
        (await PatchAsync<LotStaffMemberData>(MemberUrl(lot.Id, onDuty), new { note = "Bị sửa" }, intruder)).Status.Should().Be(HttpStatusCode.NotFound);
        (await DeleteAsync<object>(MemberUrl(lot.Id, onDuty), intruder)).Status.Should().Be(HttpStatusCode.NotFound);
        (await AssignAsync(Guid.NewGuid(), free, owner)).Status.Should().Be(HttpStatusCode.NotFound);

        (await ActiveCountAsync(free)).Should().Be(0);
        var kept = await Factory.WithDbAsync(db => db.StaffAssignments.SingleAsync(a => a.StaffUserId == onDuty));
        kept.Should().BeEquivalentTo(new { IsActive = true, Note = "Ca sáng" });
    }

    [Fact]
    public async Task OnlyManagers_CanUseTheseEndpoints()
    {
        var owner = NewManager();
        var lot = await CreateOkAsync(owner);
        var staff = NewStaff($"Quyền {Tag()}");

        foreach (var user in new[] { NewAdmin(), NewUser("Staff"), NewUser() })
        {
            (await AssignAsync(lot.Id, staff, user)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await GetAsync<List<AvailableStaffData>>(AvailableUrl, user)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await DeleteAsync<object>(MemberUrl(lot.Id, staff), user)).Status.Should().Be(HttpStatusCode.Forbidden);
        }

        (await Client.GetAsync(AvailableUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Client.PostAsJsonAsync(StaffUrl(lot.Id), new { staffUserId = staff })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ActiveCountAsync(staff)).Should().Be(0);
    }
}
