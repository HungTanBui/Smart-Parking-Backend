using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Constants;

namespace SmartParking.Identity.Tests.UnitTests.Domain;

public class RoleTests
{
    [Fact]
    public void Role_Properties_ShouldBeAssignable()
    {
        var role = Role.Create(Roles.Admin, "Administrator role", Roles.AdminId);

        role.RoleId.Should().Be(Roles.AdminId);
        role.RoleName.Should().Be("Admin");
        role.Description.Should().Be("Administrator role");
        role.Users.Should().BeEmpty();
    }

    [Fact]
    public void Role_Create_WithDefaults_ShouldSetExpectedValues()
    {
        var role = Role.Create("User");

        role.RoleId.Should().Be(0);
        role.RoleName.Should().Be("User");
        role.Description.Should().BeNull();
    }

    [Fact]
    public void Role_Update_ShouldUpdateProperties()
    {
        var role = Role.Create("Initial", "Initial Desc", 10);
        role.Update("UpdatedName", "Updated Desc");

        role.RoleName.Should().Be("UpdatedName");
        role.Description.Should().Be("Updated Desc");
    }

    [Fact]
    public void RolesConstants_ShouldHaveExpectedValues()
    {
        Roles.AdminId.Should().Be(1);
        Roles.ManagerId.Should().Be(2);
        Roles.StaffId.Should().Be(3);
        Roles.UserId.Should().Be(4);
        Roles.Admin.Should().Be("Admin");
        Roles.User.Should().Be("User");
    }
}
