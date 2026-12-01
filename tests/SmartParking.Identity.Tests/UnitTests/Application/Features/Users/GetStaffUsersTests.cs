using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Features.Users;

public class GetStaffUsersTests
{
    private readonly Mock<IUserRepository> _userRepoMock;
    private readonly Mock<IStaffAssignmentGrpcGateway> _assignmentGatewayMock;
    private readonly GetStaffUsersHandler _handler;

    public GetStaffUsersTests()
    {
        _userRepoMock = new Mock<IUserRepository>();
        _assignmentGatewayMock = new Mock<IStaffAssignmentGrpcGateway>();
        _assignmentGatewayMock
            .Setup(g => g.GetActiveAssignmentsAsync(It.IsAny<IEnumerable<Guid>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, StaffAssignmentSummary>());

        _handler = new GetStaffUsersHandler(_userRepoMock.Object, _assignmentGatewayMock.Object);
    }

    [Fact]
    public async Task Handle_WhenUsersExist_ReturnsPagedStaffUsersOrderedByName()
    {
        // Arrange
        var staffRole = Role.Create(Roles.Staff, "Parking Lot Staff", Roles.StaffId);

        var staff1 = User.Create("staff1@gmail.com", "hash", "Nguyễn Văn B", "0900000001", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff1, staffRole);

        var staff2 = User.Create("staff2@gmail.com", "hash", "An Văn A", "0900000002", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff2, staffRole);

        _userRepoMock.Setup(r => r.GetStaffUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User> { staff1, staff2 });

        // Act
        var result = await _handler.Handle(new GetStaffUsersQuery(1, 6), CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(1, result.TotalPages);
        Assert.Equal(1, result.Page);
        Assert.Equal(6, result.PageSize);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal("An Văn A", result.Items[0].FullName);
        Assert.Equal("staff2@gmail.com", result.Items[0].Email);
        Assert.Equal("Nguyễn Văn B", result.Items[1].FullName);
        Assert.Equal("staff1@gmail.com", result.Items[1].Email);
    }

    [Fact]
    public async Task Handle_WithSearchFilter_FiltersMatchingStaff()
    {
        // Arrange
        var staffRole = Role.Create(Roles.Staff, "Staff", Roles.StaffId);
        var staff1 = User.Create("an@gmail.com", "hash", "Nguyễn Văn An", "0901111111", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff1, staffRole);

        var staff2 = User.Create("binh@gmail.com", "hash", "Trần Bình", "0902222222", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff2, staffRole);

        _userRepoMock.Setup(r => r.GetStaffUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User> { staff1, staff2 });

        // Act: Search for "Bình"
        var result = await _handler.Handle(new GetStaffUsersQuery(1, 6, Search: "Bình"), CancellationToken.None);

        // Assert
        Assert.Single(result.Items);
        Assert.Equal("Trần Bình", result.Items[0].FullName);
    }

    [Fact]
    public async Task Handle_WithAssignmentFilter_ReturnsAssignedOnly()
    {
        // Arrange
        var staffRole = Role.Create(Roles.Staff, "Staff", Roles.StaffId);
        var staff1 = User.Create("staff1@gmail.com", "hash", "Nguyễn Văn An", "0901111111", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff1, staffRole);

        var staff2 = User.Create("staff2@gmail.com", "hash", "Trần Bình", "0902222222", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff2, staffRole);

        _userRepoMock.Setup(r => r.GetStaffUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User> { staff1, staff2 });

        var lotId = Guid.NewGuid();
        var assignment = new StaffAssignmentSummary(Guid.NewGuid(), staff1.UserId, lotId, "Bãi Quận 1", "LOT-01", DateTimeOffset.UtcNow);
        _assignmentGatewayMock
            .Setup(g => g.GetActiveAssignmentsAsync(It.IsAny<IEnumerable<Guid>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, StaffAssignmentSummary> { [staff1.UserId] = assignment });

        // Act: IsAssigned = true
        var result = await _handler.Handle(new GetStaffUsersQuery(1, 6, IsAssigned: true), CancellationToken.None);

        // Assert
        Assert.Single(result.Items);
        Assert.Equal("Nguyễn Văn An", result.Items[0].FullName);
    }

    [Fact]
    public async Task Handle_WithParkingLotIdFilter_ReturnsStaffAssignedToThatLot()
    {
        // Arrange
        var staffRole = Role.Create(Roles.Staff, "Staff", Roles.StaffId);
        var staff1 = User.Create("staff1@gmail.com", "hash", "Nguyễn Văn An", "0901111111", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff1, staffRole);

        var staff2 = User.Create("staff2@gmail.com", "hash", "Trần Bình", "0902222222", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff2, staffRole);

        _userRepoMock.Setup(r => r.GetStaffUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User> { staff1, staff2 });

        var lot1Id = Guid.NewGuid();
        var lot2Id = Guid.NewGuid();
        var assign1 = new StaffAssignmentSummary(Guid.NewGuid(), staff1.UserId, lot1Id, "Bãi Quận 1", "LOT-01", DateTimeOffset.UtcNow);
        var assign2 = new StaffAssignmentSummary(Guid.NewGuid(), staff2.UserId, lot2Id, "Bãi Quận 2", "LOT-02", DateTimeOffset.UtcNow);

        _assignmentGatewayMock
            .Setup(g => g.GetActiveAssignmentsAsync(It.IsAny<IEnumerable<Guid>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, StaffAssignmentSummary>
            {
                [staff1.UserId] = assign1,
                [staff2.UserId] = assign2
            });

        // Act: Filter by lot2Id
        var result = await _handler.Handle(new GetStaffUsersQuery(1, 6, ParkingLotId: lot2Id.ToString()), CancellationToken.None);

        // Assert
        Assert.Single(result.Items);
        Assert.Equal("Trần Bình", result.Items[0].FullName);
    }

    [Fact]
    public async Task Handle_AsManager_ReturnsOwnLotAndUnassignedStaff_ExcludesOtherAndUnmanagedLots()
    {
        var managerId = Guid.NewGuid();
        var otherManagerId = Guid.NewGuid();

        var ownLotStaff = User.Create("own@gmail.com", "hash", "Own Staff", "0901111111", Roles.StaffId);
        var unassignedStaff = User.Create("free@gmail.com", "hash", "Free Staff", "0902222222", Roles.StaffId);
        var otherLotStaff = User.Create("other@gmail.com", "hash", "Other Staff", "0903333333", Roles.StaffId);
        var unmanagedLotStaff = User.Create("unmanaged@gmail.com", "hash", "Unmanaged Staff", "0904444444", Roles.StaffId);

        _userRepoMock.Setup(r => r.GetStaffUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([ownLotStaff, unassignedStaff, otherLotStaff, unmanagedLotStaff]);

        _assignmentGatewayMock
            .Setup(g => g.GetActiveAssignmentsAsync(It.IsAny<IEnumerable<Guid>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, StaffAssignmentSummary>
            {
                [ownLotStaff.UserId] = new(Guid.NewGuid(), ownLotStaff.UserId, Guid.NewGuid(), "Own Lot", "OWN-1", DateTimeOffset.UtcNow, managerId),
                [otherLotStaff.UserId] = new(Guid.NewGuid(), otherLotStaff.UserId, Guid.NewGuid(), "Other Lot", "OTH-1", DateTimeOffset.UtcNow, otherManagerId),
                [unmanagedLotStaff.UserId] = new(Guid.NewGuid(), unmanagedLotStaff.UserId, Guid.NewGuid(), "Unmanaged Lot", "UNM-1", DateTimeOffset.UtcNow, null)
            });

        var result = await _handler.Handle(
            new GetStaffUsersQuery(1, 10, CallerUserId: managerId, CallerRole: Roles.Manager),
            CancellationToken.None);

        result.TotalCount.Should().Be(2);
        result.Items.Select(x => x.UserId).Should().BeEquivalentTo([ownLotStaff.UserId, unassignedStaff.UserId]);
    }

    [Fact]
    public async Task Handle_AsManagerWithForeignParkingLotFilter_ReturnsEmptyPage()
    {
        var managerId = Guid.NewGuid();
        var otherManagerId = Guid.NewGuid();
        var ownLotId = Guid.NewGuid();
        var foreignLotId = Guid.NewGuid();

        var ownLotStaff = User.Create("own@gmail.com", "hash", "Own Staff", "0901111111", Roles.StaffId);
        var unassignedStaff = User.Create("free@gmail.com", "hash", "Free Staff", "0902222222", Roles.StaffId);
        var foreignLotStaff = User.Create("foreign@gmail.com", "hash", "Foreign Staff", "0903333333", Roles.StaffId);

        _userRepoMock.Setup(r => r.GetStaffUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([ownLotStaff, unassignedStaff, foreignLotStaff]);

        _assignmentGatewayMock
            .Setup(g => g.GetActiveAssignmentsAsync(It.IsAny<IEnumerable<Guid>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, StaffAssignmentSummary>
            {
                [ownLotStaff.UserId] = new(Guid.NewGuid(), ownLotStaff.UserId, ownLotId, "Own Lot", "OWN-1", DateTimeOffset.UtcNow, managerId),
                [foreignLotStaff.UserId] = new(Guid.NewGuid(), foreignLotStaff.UserId, foreignLotId, "Foreign Lot", "FOR-1", DateTimeOffset.UtcNow, otherManagerId)
            });

        var result = await _handler.Handle(
            new GetStaffUsersQuery(1, 6, ParkingLotId: foreignLotId.ToString(), CallerUserId: managerId, CallerRole: Roles.Manager),
            CancellationToken.None);

        result.Items.Should().BeEmpty();
        result.TotalCount.Should().Be(0);
        result.TotalPages.Should().Be(0);
    }

    [Fact]
    public async Task Handle_AsManagerWithOwnParkingLotFilter_ReturnsOwnLotStaff()
    {
        var managerId = Guid.NewGuid();
        var ownLotId = Guid.NewGuid();

        var ownLotStaff = User.Create("own@gmail.com", "hash", "Own Staff", "0901111111", Roles.StaffId);
        var unassignedStaff = User.Create("free@gmail.com", "hash", "Free Staff", "0902222222", Roles.StaffId);

        _userRepoMock.Setup(r => r.GetStaffUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([ownLotStaff, unassignedStaff]);

        _assignmentGatewayMock
            .Setup(g => g.GetActiveAssignmentsAsync(It.IsAny<IEnumerable<Guid>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, StaffAssignmentSummary>
            {
                [ownLotStaff.UserId] = new(Guid.NewGuid(), ownLotStaff.UserId, ownLotId, "Own Lot", "OWN-1", DateTimeOffset.UtcNow, managerId)
            });

        var result = await _handler.Handle(
            new GetStaffUsersQuery(1, 6, ParkingLotId: ownLotId.ToString(), CallerUserId: managerId, CallerRole: Roles.Manager),
            CancellationToken.None);

        result.Items.Should().ContainSingle().Which.UserId.Should().Be(ownLotStaff.UserId);
    }

    [Fact]
    public async Task Handle_AsAdmin_ReturnsStaffFromAllLotsAndUnassigned()
    {
        var adminId = Guid.NewGuid();
        var manager1 = Guid.NewGuid();
        var manager2 = Guid.NewGuid();

        var staff1 = User.Create("s1@gmail.com", "hash", "Staff 1", null, Roles.StaffId);
        var staff2 = User.Create("s2@gmail.com", "hash", "Staff 2", null, Roles.StaffId);
        var staff3 = User.Create("s3@gmail.com", "hash", "Staff 3", null, Roles.StaffId);

        _userRepoMock.Setup(r => r.GetStaffUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([staff1, staff2, staff3]);

        _assignmentGatewayMock
            .Setup(g => g.GetActiveAssignmentsAsync(It.IsAny<IEnumerable<Guid>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, StaffAssignmentSummary>
            {
                [staff1.UserId] = new(Guid.NewGuid(), staff1.UserId, Guid.NewGuid(), "Lot 1", "L1", DateTimeOffset.UtcNow, manager1),
                [staff2.UserId] = new(Guid.NewGuid(), staff2.UserId, Guid.NewGuid(), "Lot 2", "L2", DateTimeOffset.UtcNow, manager2)
            });

        var result = await _handler.Handle(
            new GetStaffUsersQuery(1, 10, CallerUserId: adminId, CallerRole: Roles.Admin),
            CancellationToken.None);

        result.TotalCount.Should().Be(3);
        result.Items.Select(x => x.UserId).Should().BeEquivalentTo([staff1.UserId, staff2.UserId, staff3.UserId]);
    }

    [Fact]
    public async Task Handle_AsManagerWithoutCallerUserId_ThrowsUnauthorizedException()
    {
        var act = () => _handler.Handle(
            new GetStaffUsersQuery(1, 6, CallerUserId: null, CallerRole: Roles.Manager),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>();
    }
}
