using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.Controllers;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.DeleteUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;
using SmartParking.Identity.Application.Features.AdminUsers.DTOs;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetManagers;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserById;
using SmartParking.Identity.Application.Features.AdminUsers.Queries.GetUserStats;
using SmartParking.Identity.Application.Features.Auth.Commands.Logout;

namespace SmartParking.Identity.Tests.UnitTests.API;

/// <summary>
/// Unit tests for <see cref="AdminUsersController"/>.
/// </summary>
public class AdminUsersControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly AdminUsersController _controller;
    private readonly Guid _currentAdminId = Guid.NewGuid();

    /// <summary>
    /// Initializes test dependencies and admin user context.
    /// </summary>
    public AdminUsersControllerTests()
    {
        _controller = new AdminUsersController(_senderMock.Object);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, _currentAdminId.ToString()),
            new(ClaimTypes.Role, "Admin")
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
    }

    /// <summary>
    /// Helper to create a dummy ManagedUserDto.
    /// </summary>
    private static ManagedUserDto CreateManagedUserDto(Guid userId, string email = "user@gmail.com", string role = "user")
    {
        return new ManagedUserDto(
            Id: userId.ToString(),
            Email: email,
            FullName: "Test User",
            PhoneNumber: "0901234567",
            Role: role,
            IsActive: true,
            CreatedAt: DateTime.UtcNow);
    }

    /// <summary>
    /// Tests that GetUsers returns 200 OK with paginated user results.
    /// </summary>
    [Fact]
    public async Task GetUsers_ShouldReturnOkWithPagedUsers()
    {
        // Arrange
        var userDto = CreateManagedUserDto(Guid.NewGuid());
        var pagedResult = new PagedUsersResultDto(new List<ManagedUserDto> { userDto }, 1, 1, 7, 1);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetPagedUsersQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedResult);

        // Act
        var result = await _controller.GetUsers(1, 7, null, null, null, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var response = Assert.IsType<ApiResponse<PagedUsersResultDto>>(okResult.Value);
        response.Data!.Items.Should().HaveCount(1);
    }

    /// <summary>
    /// Tests that GetManagers returns 200 OK with list of managers.
    /// </summary>
    [Fact]
    public async Task GetManagers_ShouldReturnOkWithManagersList()
    {
        // Arrange
        var managerId = Guid.NewGuid().ToString();
        var list = new List<ManagerOptionDto> { new(managerId, "manager@gmail.com", "Manager One", true) };

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetManagersQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(list);

        // Act
        var result = await _controller.GetManagers(null, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var response = Assert.IsType<ApiResponse<IReadOnlyList<ManagerOptionDto>>>(okResult.Value);
        response.Data!.Should().HaveCount(1);
        var item = JsonDocument.Parse(JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web)))
            .RootElement.GetProperty("data")[0];
        item.TryGetProperty("role", out _).Should().BeFalse();
        item.TryGetProperty("createdAt", out _).Should().BeFalse();
        item.TryGetProperty("roleName", out _).Should().BeFalse();
        item.TryGetProperty("id", out _).Should().BeFalse();
        item.TryGetProperty("status", out _).Should().BeFalse();
        item.GetProperty("userId").GetString().Should().Be(managerId);
        item.GetProperty("isActive").GetBoolean().Should().BeTrue();
    }

    /// <summary>
    /// Tests that GetStats returns 200 OK with user statistics.
    /// </summary>
    [Fact]
    public async Task GetStats_ShouldReturnOkWithUserStats()
    {
        // Arrange
        var statsDto = new UserManagementStatsDto(100, 90, 10, 2, 5, 10, 83);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetUserStatsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(statsDto);

        // Act
        var result = await _controller.GetStats(CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var response = Assert.IsType<ApiResponse<UserManagementStatsDto>>(okResult.Value);
        response.Data!.TotalUsers.Should().Be(100);
    }

    /// <summary>
    /// Tests that GetUserById returns 200 OK with user details when found.
    /// </summary>
    [Fact]
    public async Task GetUserById_ShouldReturnOkWithUserDetails()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var userDto = CreateManagedUserDto(userId);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetUserByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(userDto);

        // Act
        var result = await _controller.GetUserById(userId.ToString(), CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var response = Assert.IsType<ApiResponse<ManagedUserDto>>(okResult.Value);
        response.Data!.Id.Should().Be(userId.ToString());
        var item = JsonDocument.Parse(JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web)))
            .RootElement.GetProperty("data");
        item.TryGetProperty("avatarUrl", out _).Should().BeFalse();
        item.TryGetProperty("userId", out _).Should().BeFalse();
        item.TryGetProperty("roleName", out _).Should().BeFalse();
        item.TryGetProperty("status", out _).Should().BeFalse();
    }

    /// <summary>
    /// Tests that CreateUser returns 201 Created with created user profile.
    /// </summary>
    [Fact]
    public async Task CreateUser_ShouldReturnCreatedWithUserProfile()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var userDto = CreateManagedUserDto(userId, "newuser@gmail.com", "staff");

        _senderMock
            .Setup(s => s.Send(It.IsAny<CreateUserCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(userDto);

        var request = new CreateUserRequest
        {
            FullName = "New Staff",
            Email = "newuser@gmail.com",
            PhoneNumber = "0909999999",
            Password = "Password@123",
            Role = "staff",
            IsActive = true
        };

        // Act
        var result = await _controller.CreateUser(request, CancellationToken.None);

        // Assert
        var createdResult = Assert.IsType<ObjectResult>(result);
        createdResult.StatusCode.Should().Be(StatusCodes.Status201Created);
        var response = Assert.IsType<ApiResponse<ManagedUserDto>>(createdResult.Value);
        response.Data!.Email.Should().Be("newuser@gmail.com");
    }

    /// <summary>
    /// Tests that UpdateRole updates user role and returns 200 OK.
    /// </summary>
    [Fact]
    public async Task UpdateRole_ShouldReturnOkWithUpdatedRole()
    {
        // Arrange
        var targetUserId = Guid.NewGuid();
        var userDto = CreateManagedUserDto(targetUserId, role: "manager");

        _senderMock
            .Setup(s => s.Send(It.IsAny<UpdateUserRoleCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(userDto);

        var request = new UpdateUserRoleRequest { Role = "manager" };

        // Act
        var result = await _controller.UpdateRole(targetUserId.ToString(), request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var response = Assert.IsType<ApiResponse<ManagedUserDto>>(okResult.Value);
        response.Data!.Role.Should().Be("manager");
    }

    /// <summary>
    /// Tests that ToggleStatus toggles active state and returns 200 OK for both true and false.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ToggleStatus_ShouldReturnOkWithUpdatedStatus(bool isActive)
    {
        // Arrange
        var targetUserId = Guid.NewGuid();
        var userDto = CreateManagedUserDto(targetUserId);

        _senderMock
            .Setup(s => s.Send(It.IsAny<ToggleUserStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(userDto);

        var request = new ToggleUserStatusRequest { IsActive = isActive };

        // Act
        var result = await _controller.ToggleStatus(targetUserId.ToString(), request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var response = Assert.IsType<ApiResponse<ManagedUserDto>>(okResult.Value);
        response.Success.Should().BeTrue();
    }

    /// <summary>
    /// Tests that DeleteUser removes user and returns 200 OK.
    /// </summary>
    [Fact]
    public async Task DeleteUser_ShouldReturnOkSuccessResult()
    {
        // Arrange
        var targetUserId = Guid.NewGuid();

        _senderMock
            .Setup(s => s.Send(It.IsAny<DeleteUserCommand>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _controller.DeleteUser(targetUserId.ToString(), new DeleteUserRequest { Reason = "Duplicate account" }, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        okResult.StatusCode.Should().Be(StatusCodes.Status200OK);
        var response = Assert.IsType<ApiResponse>(okResult.Value);
        response.Success.Should().BeTrue();
    }

    /// <summary>
    /// Tests AuthController Logout claim resolution branches (Sub claim vs missing claim).
    /// </summary>
    [Fact]
    public async Task AuthController_Logout_WithSubClaimOrNoClaim_ShouldCoverAllBranches()
    {
        var authController = new AuthController(_senderMock.Object);
        var subId = Guid.NewGuid();

        var subIdentity = new ClaimsIdentity(new[] { new Claim(JwtRegisteredClaimNames.Sub, subId.ToString()) }, "TestAuth");
        authController.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(subIdentity) }
        };

        var res1 = await authController.Logout(CancellationToken.None);
        res1.Should().BeOfType<OkObjectResult>();
        _senderMock.Verify(s => s.Send(It.Is<LogoutCommand>(c => c.UserId == subId), It.IsAny<CancellationToken>()), Times.Once);

        authController.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
        };
        var res2 = await authController.Logout(CancellationToken.None);
        res2.Should().BeOfType<OkObjectResult>();
    }
}
