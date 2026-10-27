using Moq;
using SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;
using Xunit;

namespace SmartParking.Identity.Tests.UnitTests.Application.Features.Users;

public class GetStaffUsersTests
{
    private readonly Mock<IUserRepository> _userRepoMock;
    private readonly GetStaffUsersHandler _handler;

    public GetStaffUsersTests()
    {
        _userRepoMock = new Mock<IUserRepository>();
        _handler = new GetStaffUsersHandler(_userRepoMock.Object);
    }

    [Fact]
    public async Task Handle_WhenUsersExist_ReturnsOnlyStaffUsersOrderedByName()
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
        var result = await _handler.Handle(new GetStaffUsersQuery(), CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(2, result.Count);
        Assert.Equal("An Văn A", result[0].FullName);
        Assert.Equal("staff2@gmail.com", result[0].Email);
        Assert.Equal("Nguyễn Văn B", result[1].FullName);
        Assert.Equal("staff1@gmail.com", result[1].Email);
    }
}
