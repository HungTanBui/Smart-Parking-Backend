using Moq;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;
using Xunit;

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
        var adminRole = Role.Create("Admin", "Administrator", 1);
        var userRole = Role.Create("User", "Customer", 2);

        var staff1 = User.Create("staff1@gmail.com", "hash", "Nguyễn Văn B", "0900000001", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff1, staffRole);

        var staff2 = User.Create("staff2@gmail.com", "hash", "An Văn A", "0900000002", Roles.StaffId);
        typeof(User).GetProperty("Role")?.SetValue(staff2, staffRole);

        var admin = User.Create("admin@gmail.com", "hash", "Admin User", "0900000003", 1);
        typeof(User).GetProperty("Role")?.SetValue(admin, adminRole);

        var customer = User.Create("cust@gmail.com", "hash", "Khách Hàng", "0900000004", 2);
        typeof(User).GetProperty("Role")?.SetValue(customer, userRole);

        var allUsers = new List<User> { staff1, admin, staff2, customer };
        _userRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(allUsers);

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

        _userRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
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

        _userRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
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
        Assert.NotNull(result.Items[0].CurrentAssignment);
        Assert.Equal("Bãi Quận 1", result.Items[0].CurrentAssignment!.LotName);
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

        _userRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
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
        Assert.Equal("Bãi Quận 2", result.Items[0].CurrentAssignment!.LotName);
    }
}
