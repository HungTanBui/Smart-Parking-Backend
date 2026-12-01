using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Models.Exceptions;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.DeleteUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetManagers;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserById;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserStats;
using SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;
using SmartParking.Identity.Domain.Models;

namespace SmartParking.Identity.Tests.UnitTests.Application.AdminUsers;

public class AdminUsersHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IRoleRepository> _roleRepoMock = new();
    private readonly Mock<IPasswordHasher> _passwordHasherMock = new();
    private readonly Mock<IUserSessionService> _sessionServiceMock = new();

    [Fact]
    public async Task GetPagedUsersHandler_ShouldReturnPagedResults()
    {
        var role = Role.Create(Roles.Admin, "Admin", Roles.AdminId);
        var user = User.CreateByAdmin("admin@gmail.com", "hash", "Admin User", "0901234567", Roles.AdminId);
        typeof(User).GetProperty("Role")!.SetValue(user, role);

        _userRepoMock.Setup(r => r.GetPagedAsync(1, 7, null, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<User> { user }, 1));

        var handler = new GetPagedUsersHandler(_userRepoMock.Object);
        var result = await handler.Handle(new GetPagedUsersQuery(1, 7), CancellationToken.None);

        result.Should().NotBeNull();
        result.Items.Should().HaveCount(1);
        result.Items[0].Email.Should().Be("admin@gmail.com");
        result.Items[0].Role.Should().Be("admin");
        result.TotalCount.Should().Be(1);
        result.TotalPages.Should().Be(1);
    }

    [Fact]
    public async Task GetPagedUsersHandler_WithEdgeCases_CoversAllTernaryBranches()
    {
        var userWithoutRole = User.CreateByAdmin("norole@gmail.com", "hash", "No Role", null, Roles.UserId);
        var roleNullName = Role.Create("temp", "desc", 99);
        typeof(Role).GetProperty("RoleName")!.SetValue(roleNullName, null);
        var userWithNullRoleName = User.CreateByAdmin("nullrolename@gmail.com", "hash", "Null RoleName", null, Roles.UserId);
        typeof(User).GetProperty("Role")!.SetValue(userWithNullRoleName, roleNullName);

        _userRepoMock.Setup(r => r.GetPagedAsync(1, 6, null, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<User> { userWithoutRole, userWithNullRoleName }, 0));

        var handler = new GetPagedUsersHandler(_userRepoMock.Object);
        var query = new GetPagedUsersQuery(Page: 0, PageSize: 0, Search: null, Role: null, Status: null);
        var result = await handler.Handle(query, CancellationToken.None);

        result.Page.Should().Be(1);
        result.PageSize.Should().Be(6);
        result.TotalPages.Should().Be(0);
        result.Items[0].Role.Should().Be("user");
        result.Items[1].Role.Should().Be("user");
    }

    [Fact]
    public async Task GetManagersHandler_ShouldReturnListOfManagers()
    {
        var role = Role.Create(Roles.Manager, "Manager", Roles.ManagerId);
        var manager1 = User.CreateByAdmin("manager1@gmail.com", "hash", "Manager One", "0901111111", Roles.ManagerId);
        typeof(User).GetProperty("Role")!.SetValue(manager1, role);

        var manager2 = User.CreateByAdmin("manager2@gmail.com", "hash", "Manager Two", "0902222222", Roles.ManagerId);

        var roleNullName = Role.Create("temp", "desc", Roles.ManagerId);
        typeof(Role).GetProperty("RoleName")!.SetValue(roleNullName, null);
        var manager3 = User.CreateByAdmin("manager3@gmail.com", "hash", "Manager Three", "0903333333", Roles.ManagerId);
        typeof(User).GetProperty("Role")!.SetValue(manager3, roleNullName);

        _userRepoMock.Setup(r => r.GetByRoleNameAsync(Roles.Manager, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User> { manager1, manager2, manager3 });

        var handler = new GetManagersHandler(_userRepoMock.Object);
        var result = await handler.Handle(new GetManagersQuery(), CancellationToken.None);

        result.Should().NotBeNull();
        result.Should().HaveCount(3);
        result[0].Email.Should().Be("manager1@gmail.com");
        result[0].UserId.Should().Be(manager1.UserId.ToString());
        result[0].FullName.Should().Be("Manager One");
        result[1].Email.Should().Be("manager2@gmail.com");
        result[2].IsActive.Should().Be(manager3.Status);
    }

    [Fact]
    public async Task GetUserByIdHandler_WhenUserExists_ShouldReturnDto()
    {
        var role = Role.Create(Roles.Manager, "Manager", Roles.ManagerId);
        var user = User.CreateByAdmin("manager@gmail.com", "hash", "Manager User", "0912345678", Roles.ManagerId);
        typeof(User).GetProperty("Role")!.SetValue(user, role);

        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new GetUserByIdHandler(_userRepoMock.Object);
        var result = await handler.Handle(new GetUserByIdQuery(user.UserId.ToString()), CancellationToken.None);

        result.Should().NotBeNull();
        result.Email.Should().Be("manager@gmail.com");
        result.Role.Should().Be("manager");

        var userNoRole = User.CreateByAdmin("norole@gmail.com", "hash", "No Role", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("norole@gmail.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(userNoRole);
        var resNoRole = await handler.Handle(new GetUserByIdQuery("norole@gmail.com"), CancellationToken.None);
        resNoRole.Role.Should().Be("user");

        var roleNullName = Role.Create("temp", "desc", Roles.UserId);
        typeof(Role).GetProperty("RoleName")!.SetValue(roleNullName, null);
        typeof(User).GetProperty("Role")!.SetValue(userNoRole, roleNullName);
        var resNullRoleName = await handler.Handle(new GetUserByIdQuery("norole@gmail.com"), CancellationToken.None);
        resNullRoleName.Role.Should().Be("user");
    }

    [Fact]
    public async Task GetUserByIdHandler_WhenUserNotFound_ShouldThrowNotFoundException()
    {
        _userRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var handler = new GetUserByIdHandler(_userRepoMock.Object);
        var act = () => handler.Handle(new GetUserByIdQuery(Guid.NewGuid().ToString()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetUserStatsHandler_ShouldReturnStats()
    {
        _userRepoMock.Setup(r => r.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserStatsResult(16, 13, 3, 1, 3, 4, 8));

        var handler = new GetUserStatsHandler(_userRepoMock.Object);
        var result = await handler.Handle(new GetUserStatsQuery(), CancellationToken.None);

        result.Should().NotBeNull();
        result.TotalUsers.Should().Be(16);
        result.ActiveUsers.Should().Be(13);
        result.InactiveUsers.Should().Be(3);
        result.CustomerCount.Should().Be(8);
    }

    [Fact]
    public async Task CreateUserHandler_WhenValid_ShouldCreateAndReturnUser()
    {
        var role = Role.Create(Roles.Staff, "Staff", Roles.StaffId);
        _userRepoMock.Setup(r => r.ExistsByEmailAsync("staff@gmail.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _roleRepoMock.Setup(r => r.GetByIdAsync(Roles.StaffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(role);
        _passwordHasherMock.Setup(p => p.Hash("Password@123"))
            .Returns("hashedPassword");

        var handler = new CreateUserHandler(_userRepoMock.Object, _roleRepoMock.Object, _passwordHasherMock.Object);
        var result = await handler.Handle(new CreateUserCommand(
            "Staff Member",
            "staff@gmail.com",
            "0987654321",
            "Password@123",
            "staff",
            true
        ), CancellationToken.None);

        result.Should().NotBeNull();
        result.Email.Should().Be("staff@gmail.com");
        result.FullName.Should().Be("Staff Member");
        result.Role.Should().Be("staff");
        result.IsActive.Should().BeTrue();

        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateUserHandler_WhenDuplicateEmail_ShouldThrowInvalidOperationException()
    {
        _userRepoMock.Setup(r => r.ExistsByEmailAsync("duplicate@gmail.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var handler = new CreateUserHandler(_userRepoMock.Object, _roleRepoMock.Object, _passwordHasherMock.Object);
        var act = () => handler.Handle(new CreateUserCommand(
            "Name",
            "duplicate@gmail.com",
            null,
            null,
            "user",
            true
        ), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(AuthMessages.EmailAlreadyInUse);
    }

    [Fact]
    public async Task CreateUserHandler_WhenRoleNotFound_ShouldThrowInvalidOperationException()
    {
        _userRepoMock.Setup(r => r.ExistsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _roleRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Role?)null);

        var handler = new CreateUserHandler(_userRepoMock.Object, _roleRepoMock.Object, _passwordHasherMock.Object);
        var act = () => handler.Handle(new CreateUserCommand("Name", "new@gmail.com", null, null, "admin", true), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(AuthMessages.RoleNotFound);
    }

    [Theory]
    [InlineData("admin", Roles.AdminId)]
    [InlineData("manager", Roles.ManagerId)]
    [InlineData("other_role", Roles.UserId)]
    public async Task CreateUserHandler_WithVariousRoles_ShouldResolveRoleAndHashGivenPassword(string roleInput, int expectedRoleId)
    {
        var role = Role.Create(roleInput, roleInput, expectedRoleId);
        _userRepoMock.Setup(r => r.ExistsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _roleRepoMock.Setup(r => r.GetByIdAsync(expectedRoleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(role);
        _passwordHasherMock.Setup(p => p.Hash("Strong#Pass9"))
            .Returns("hashedPassword");

        var handler = new CreateUserHandler(_userRepoMock.Object, _roleRepoMock.Object, _passwordHasherMock.Object);
        var result = await handler.Handle(new CreateUserCommand(
            "Auto User",
            $"{roleInput}@gmail.com",
            null,
            "Strong#Pass9",
            roleInput,
            false
        ), CancellationToken.None);

        result.Should().NotBeNull();
        result.IsActive.Should().BeFalse();
        _passwordHasherMock.Verify(p => p.Hash("Strong#Pass9"), Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateUserHandler_WhenPasswordMissing_ShouldRejectWithoutDefaultPassword(string? password)
    {
        _userRepoMock.Setup(r => r.ExistsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _roleRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Role.Create(Roles.Staff, "Staff", Roles.StaffId));

        var handler = new CreateUserHandler(_userRepoMock.Object, _roleRepoMock.Object, _passwordHasherMock.Object);
        var act = () => handler.Handle(new CreateUserCommand("Name", "new@gmail.com", null, password, "staff"), CancellationToken.None);

        await act.Should().ThrowAsync<SmartParking.Identity.Application.Common.Exceptions.BusinessRuleException>().WithMessage(AuthMessages.PasswordRequired);
        _passwordHasherMock.Verify(p => p.Hash(It.IsAny<string>()), Times.Never);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateUserRoleHandler_WhenValid_ShouldUpdateRole()
    {
        var role = Role.Create(Roles.Manager, "Manager", Roles.ManagerId);
        var user = User.CreateByAdmin("user@gmail.com", "hash", "Some User", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _roleRepoMock.Setup(r => r.GetByIdAsync(Roles.ManagerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(role);

        var handler = new UpdateUserRoleHandler(_userRepoMock.Object, _roleRepoMock.Object);
        var result = await handler.Handle(new UpdateUserRoleCommand(
            user.UserId.ToString(),
            "manager"
        ), CancellationToken.None);

        result.Should().NotBeNull();
        result.Role.Should().Be("manager");
        user.RoleId.Should().Be(Roles.ManagerId);
        _userRepoMock.Verify(r => r.Update(user), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateUserRoleHandler_WhenSelfDemotion_ShouldThrowInvalidOperationException()
    {
        var adminId = Guid.NewGuid();
        var user = User.CreateByAdmin("admin@gmail.com", "hash", "Admin", null, Roles.AdminId);
        typeof(User).GetProperty("UserId")!.SetValue(user, adminId);

        _userRepoMock.Setup(r => r.GetByIdAsync(adminId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new UpdateUserRoleHandler(_userRepoMock.Object, _roleRepoMock.Object);
        var act = () => handler.Handle(new UpdateUserRoleCommand(
            adminId.ToString(),
            "staff",
            adminId
        ), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(AdminUserMessages.SelfDemotionForbidden);
    }

    [Fact]
    public async Task ToggleUserStatusHandler_WhenDeactivated_ShouldRevokeSession()
    {
        var user = User.CreateByAdmin("target@gmail.com", "hash", "Target", null, Roles.UserId, true);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new ToggleUserStatusHandler(_userRepoMock.Object, _sessionServiceMock.Object);
        var result = await handler.Handle(new ToggleUserStatusCommand(
            user.UserId.ToString(),
            false,
            Guid.NewGuid() // Different admin
        ), CancellationToken.None);

        result.Should().NotBeNull();
        result.IsActive.Should().BeFalse();
        user.Status.Should().BeFalse();
        _sessionServiceMock.Verify(s => s.RevokeSessionAsync(user.UserId, It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.Update(user), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        // Also test when Role is populated and when RoleName is null and found by email
        var role = Role.Create(Roles.Staff, "Staff", Roles.StaffId);
        typeof(User).GetProperty("Role")!.SetValue(user, role);
        _userRepoMock.Setup(r => r.GetByEmailAsync("target@gmail.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var resActive = await handler.Handle(new ToggleUserStatusCommand("target@gmail.com", true), CancellationToken.None);
        resActive.Role.Should().Be("staff");

        typeof(Role).GetProperty("RoleName")!.SetValue(role, null);
        var resNullRoleName = await handler.Handle(new ToggleUserStatusCommand("target@gmail.com", true), CancellationToken.None);
        resNullRoleName.Role.Should().Be("user");
    }

    [Fact]
    public async Task ToggleUserStatusHandler_WhenSelfDeactivation_ShouldThrowInvalidOperationException()
    {
        var adminId = Guid.NewGuid();
        var user = User.CreateByAdmin("admin@gmail.com", "hash", "Admin", null, Roles.AdminId, true);
        typeof(User).GetProperty("UserId")!.SetValue(user, adminId);

        _userRepoMock.Setup(r => r.GetByIdAsync(adminId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new ToggleUserStatusHandler(_userRepoMock.Object, _sessionServiceMock.Object);
        var act = () => handler.Handle(new ToggleUserStatusCommand(
            adminId.ToString(),
            false,
            adminId
        ), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(AdminUserMessages.SelfDeactivationForbidden);
    }

    [Fact]
    public async Task DeleteUserHandler_WhenValid_ShouldRevokeSessionAndSoftDelete()
    {
        var user = User.CreateByAdmin("target@gmail.com", "hash", "Target", null, Roles.UserId, true);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new DeleteUserHandler(_userRepoMock.Object, _sessionServiceMock.Object);
        await handler.Handle(new DeleteUserCommand(user.UserId.ToString(), Guid.NewGuid()), CancellationToken.None);

        user.IsDeleted.Should().BeTrue();
        user.DeletedAt.Should().NotBeNull();
        user.Status.Should().BeFalse();

        _sessionServiceMock.Verify(s => s.RevokeSessionAsync(user.UserId, It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.Update(user), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        // Also test DeleteUser by email
        _userRepoMock.Setup(r => r.GetByEmailAsync("target@gmail.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        await handler.Handle(new DeleteUserCommand("target@gmail.com", Guid.NewGuid()), CancellationToken.None);
        _userRepoMock.Verify(r => r.Update(user), Times.Exactly(2));
    }

    [Fact]
    public async Task DeleteUserHandler_WhenSelfDeletion_ShouldThrowInvalidOperationException()
    {
        var adminId = Guid.NewGuid();
        var user = User.CreateByAdmin("admin@gmail.com", "hash", "Admin", null, Roles.AdminId, true);
        typeof(User).GetProperty("UserId")!.SetValue(user, adminId);

        _userRepoMock.Setup(r => r.GetByIdAsync(adminId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new DeleteUserHandler(_userRepoMock.Object, _sessionServiceMock.Object);
        var act = () => handler.Handle(new DeleteUserCommand(adminId.ToString(), adminId), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(AdminUserMessages.SelfDeletionForbidden);
    }

    [Fact]
    public async Task UpdateUserRoleHandler_WhenUserFoundByEmail_ShouldUpdateRole()
    {
        var role = Role.Create(Roles.Staff, "Staff", Roles.StaffId);
        var user = User.CreateByAdmin("staff@gmail.com", "hash", "Staff User", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("staff@gmail.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _roleRepoMock.Setup(r => r.GetByIdAsync(Roles.StaffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(role);

        var handler = new UpdateUserRoleHandler(_userRepoMock.Object, _roleRepoMock.Object);
        var result = await handler.Handle(new UpdateUserRoleCommand("staff@gmail.com", "staff"), CancellationToken.None);

        result.Should().NotBeNull();
        result.Role.Should().Be("staff");
        user.RoleId.Should().Be(Roles.StaffId);
    }

    [Fact]
    public async Task UpdateUserRoleHandler_WhenUserNotFound_ShouldThrowNotFoundException()
    {
        var id = Guid.NewGuid().ToString();
        _userRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var handler = new UpdateUserRoleHandler(_userRepoMock.Object, _roleRepoMock.Object);
        var act = () => handler.Handle(new UpdateUserRoleCommand(id, "admin"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task UpdateUserRoleHandler_WhenRoleNotFound_ShouldThrowInvalidOperationException()
    {
        var user = User.CreateByAdmin("user@gmail.com", "hash", "Some User", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _roleRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Role?)null);

        var handler = new UpdateUserRoleHandler(_userRepoMock.Object, _roleRepoMock.Object);
        var act = () => handler.Handle(new UpdateUserRoleCommand(user.UserId.ToString(), "custom_role"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(AuthMessages.RoleNotFound);
    }

    [Fact]
    public async Task ToggleUserStatusHandler_WhenUserNotFound_ShouldThrowNotFoundException()
    {
        _userRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var handler = new ToggleUserStatusHandler(_userRepoMock.Object, _sessionServiceMock.Object);
        var act = () => handler.Handle(new ToggleUserStatusCommand("unknown-id", true), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task DeleteUserHandler_WhenUserNotFound_ShouldThrowNotFoundException()
    {
        _userRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var handler = new DeleteUserHandler(_userRepoMock.Object, _sessionServiceMock.Object);
        var act = () => handler.Handle(new DeleteUserCommand("unknown-id"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetStaffUsersHandler_ShouldCoverAllRoleAndNavigationBranches()
    {
        var staffRole = Role.Create(Roles.Staff, "Staff", Roles.StaffId);
        var staffWithRoleObj = User.CreateByAdmin("s1@gmail.com", "hash", "Staff 1", null, 99);
        typeof(User).GetProperty("Role")!.SetValue(staffWithRoleObj, staffRole);

        var staffWithoutRoleObj = User.CreateByAdmin("s2@gmail.com", "hash", "Staff 2", null, Roles.StaffId);

        var nonStaffWithoutRoleObj = User.CreateByAdmin("u1@gmail.com", "hash", "User 1", null, Roles.UserId);

        _userRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User> { staffWithRoleObj, staffWithoutRoleObj, nonStaffWithoutRoleObj });

        var handler = new GetStaffUsersHandler(_userRepoMock.Object);
        var result = await handler.Handle(new GetStaffUsersQuery(), CancellationToken.None);

        result.Items.Should().HaveCount(2);
        result.Items.Should().Contain(x => x.Email == "s1@gmail.com");
        result.Items.Should().Contain(x => x.Email == "s2@gmail.com");
    }

    [Fact]
    public void User_SoftDelete_ShouldSetPropertiesCorrectly()
    {
        var user = User.CreateByAdmin("softdelete@example.com", "hash", "Soft Delete User", null, Roles.UserId, true);
        user.LinkGoogle("google-sub-soft");
        user.LinkVneid("vneid-sub-soft");
        user.IsDeleted.Should().BeFalse();
        user.DeletedAt.Should().BeNull();
        user.Status.Should().BeTrue();

        user.SoftDelete();

        user.IsDeleted.Should().BeTrue();
        user.DeletedAt.Should().NotBeNull();
        user.Status.Should().BeFalse();
        user.GoogleSubject.Should().BeNull();
        user.VneidSubject.Should().BeNull();
        user.VneidVerifiedAt.Should().BeNull();
    }
}
