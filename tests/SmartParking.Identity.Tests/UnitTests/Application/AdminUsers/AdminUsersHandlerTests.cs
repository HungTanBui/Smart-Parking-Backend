using FluentAssertions;
using Moq;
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
        var user = User.CreateByAdmin("admin@spacein.vn", "hash", "Admin User", "0901234567", Roles.AdminId);
        typeof(User).GetProperty("Role")!.SetValue(user, role);

        _userRepoMock.Setup(r => r.GetPagedAsync(1, 7, null, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<User> { user }, 1));

        var handler = new GetPagedUsersHandler(_userRepoMock.Object);
        var result = await handler.Handle(new GetPagedUsersQuery(1, 7), CancellationToken.None);

        result.Should().NotBeNull();
        result.Items.Should().HaveCount(1);
        result.Items[0].Email.Should().Be("admin@spacein.vn");
        result.Items[0].Role.Should().Be("admin");
        result.TotalCount.Should().Be(1);
        result.TotalPages.Should().Be(1);
    }

    [Fact]
    public async Task GetManagersHandler_ShouldReturnListOfManagers()
    {
        var role = Role.Create(Roles.Manager, "Manager", Roles.ManagerId);
        var manager1 = User.CreateByAdmin("manager1@spacein.vn", "hash", "Manager One", "0901111111", Roles.ManagerId);
        typeof(User).GetProperty("Role")!.SetValue(manager1, role);

        var manager2 = User.CreateByAdmin("manager2@spacein.vn", "hash", "Manager Two", "0902222222", Roles.ManagerId);
        typeof(User).GetProperty("Role")!.SetValue(manager2, role);

        _userRepoMock.Setup(r => r.GetByRoleNameAsync(Roles.Manager, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User> { manager1, manager2 });

        var handler = new GetManagersHandler(_userRepoMock.Object);
        var result = await handler.Handle(new GetManagersQuery(), CancellationToken.None);

        result.Should().NotBeNull();
        result.Should().HaveCount(2);
        result[0].Email.Should().Be("manager1@spacein.vn");
        result[0].Role.Should().Be("manager");
        result[1].Email.Should().Be("manager2@spacein.vn");
        result[1].Role.Should().Be("manager");
    }

    [Fact]
    public async Task GetUserByIdHandler_WhenUserExists_ShouldReturnDto()
    {
        var role = Role.Create(Roles.Manager, "Manager", Roles.ManagerId);
        var user = User.CreateByAdmin("manager@spacein.vn", "hash", "Manager User", "0912345678", Roles.ManagerId);
        typeof(User).GetProperty("Role")!.SetValue(user, role);

        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new GetUserByIdHandler(_userRepoMock.Object);
        var result = await handler.Handle(new GetUserByIdQuery(user.UserId.ToString()), CancellationToken.None);

        result.Should().NotBeNull();
        result.Email.Should().Be("manager@spacein.vn");
        result.Role.Should().Be("manager");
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
        _userRepoMock.Setup(r => r.ExistsByEmailAsync("staff@spacein.vn", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _roleRepoMock.Setup(r => r.GetByIdAsync(Roles.StaffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(role);
        _passwordHasherMock.Setup(p => p.Hash("Password@123"))
            .Returns("hashedPassword");

        var handler = new CreateUserHandler(_userRepoMock.Object, _roleRepoMock.Object, _passwordHasherMock.Object);
        var result = await handler.Handle(new CreateUserCommand(
            "Staff Member",
            "staff@spacein.vn",
            "0987654321",
            "Password@123",
            "staff",
            true
        ), CancellationToken.None);

        result.Should().NotBeNull();
        result.Email.Should().Be("staff@spacein.vn");
        result.FullName.Should().Be("Staff Member");
        result.Role.Should().Be("staff");
        result.IsActive.Should().BeTrue();

        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateUserHandler_WhenDuplicateEmail_ShouldThrowInvalidOperationException()
    {
        _userRepoMock.Setup(r => r.ExistsByEmailAsync("duplicate@spacein.vn", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var handler = new CreateUserHandler(_userRepoMock.Object, _roleRepoMock.Object, _passwordHasherMock.Object);
        var act = () => handler.Handle(new CreateUserCommand(
            "Name",
            "duplicate@spacein.vn",
            null,
            null,
            "user",
            true
        ), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(AuthMessages.EmailAlreadyInUse);
    }

    [Fact]
    public async Task UpdateUserRoleHandler_WhenValid_ShouldUpdateRole()
    {
        var role = Role.Create(Roles.Manager, "Manager", Roles.ManagerId);
        var user = User.CreateByAdmin("user@spacein.vn", "hash", "Some User", null, Roles.UserId);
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
        var user = User.CreateByAdmin("admin@spacein.vn", "hash", "Admin", null, Roles.AdminId);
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
            .WithMessage("*SELF_DEMOTION_FORBIDDEN*");
    }

    [Fact]
    public async Task ToggleUserStatusHandler_WhenDeactivated_ShouldRevokeSession()
    {
        var user = User.CreateByAdmin("target@spacein.vn", "hash", "Target", null, Roles.UserId, true);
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
    }

    [Fact]
    public async Task ToggleUserStatusHandler_WhenSelfDeactivation_ShouldThrowInvalidOperationException()
    {
        var adminId = Guid.NewGuid();
        var user = User.CreateByAdmin("admin@spacein.vn", "hash", "Admin", null, Roles.AdminId, true);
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
            .WithMessage("*SELF_DEACTIVATION_FORBIDDEN*");
    }

    [Fact]
    public async Task DeleteUserHandler_WhenValid_ShouldRevokeSessionAndDelete()
    {
        var user = User.CreateByAdmin("target@spacein.vn", "hash", "Target", null, Roles.UserId, true);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new DeleteUserHandler(_userRepoMock.Object, _sessionServiceMock.Object);
        await handler.Handle(new DeleteUserCommand(user.UserId.ToString(), Guid.NewGuid()), CancellationToken.None);

        _sessionServiceMock.Verify(s => s.RevokeSessionAsync(user.UserId, It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.Delete(user), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteUserHandler_WhenSelfDeletion_ShouldThrowInvalidOperationException()
    {
        var adminId = Guid.NewGuid();
        var user = User.CreateByAdmin("admin@spacein.vn", "hash", "Admin", null, Roles.AdminId, true);
        typeof(User).GetProperty("UserId")!.SetValue(user, adminId);

        _userRepoMock.Setup(r => r.GetByIdAsync(adminId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new DeleteUserHandler(_userRepoMock.Object, _sessionServiceMock.Object);
        var act = () => handler.Handle(new DeleteUserCommand(adminId.ToString(), adminId), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*SELF_DELETION_FORBIDDEN*");
    }
}
