using System.Security.Claims;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.Controllers;
using SmartParking.Identity.API.DTOs;
using SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;
using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;
using SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Domain.Constants;

namespace SmartParking.Identity.Tests.UnitTests.API;

public class UserControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly UserController _controller;
    private readonly Guid _userId = Guid.NewGuid();

    public UserControllerTests()
    {
        _controller = new UserController(_senderMock.Object);

        var userClaims = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, _userId.ToString()),
            new Claim(ClaimTypes.Email, "test@gmail.com")
        }, "mock_auth"));

        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = userClaims }
        };
    }

    [Fact]
    public async Task GetProfile_WhenAuthenticated_ShouldReturn200Ok()
    {
        var profileResult = new UserProfileResult(_userId, "t***@gmail.com", "User Name", "0901234567", "User", null);
        _senderMock.Setup(s => s.Send(It.Is<GetProfileQuery>(q => q.UserId == _userId), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(profileResult);

        var response = await _controller.GetProfile(CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task GetProfile_WhenNotAuthenticated_ShouldReturn401Unauthorized()
    {
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity()); // No claims

        // The error middleware turns this into a 401 with errorCode UNAUTHORIZED
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() => _controller.GetProfile(CancellationToken.None));
        ex.ErrorCode.Should().Be(ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task UpdateProfile_WhenAuthenticated_ShouldReturn200Ok()
    {
        var request = new UpdateProfileRequest("New Name", "0909090909", null, false);
        var profileResult = new UserProfileResult(_userId, "t***@gmail.com", "New Name", "0909090909", "User", null);

        _senderMock.Setup(s => s.Send(It.IsAny<UpdateProfileCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(profileResult);

        var response = await _controller.UpdateProfile(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task UpdateProfile_WhenNotAuthenticated_ShouldReturn401()
    {
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        // The error middleware turns this into a 401 with errorCode UNAUTHORIZED
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() => _controller.UpdateProfile(new UpdateProfileRequest("Name", null, null, false), CancellationToken.None));
        ex.ErrorCode.Should().Be(ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task ChangePassword_WhenAuthenticated_ShouldReturn200Ok()
    {
        var request = new ChangePasswordRequest("OldPass123!", "NewPass123!");
        _senderMock.Setup(s => s.Send(It.IsAny<ChangePasswordCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(true);

        var response = await _controller.ChangePassword(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task ChangePassword_WhenNotAuthenticated_ShouldReturn401()
    {
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        // The error middleware turns this into a 401 with errorCode UNAUTHORIZED
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() => _controller.ChangePassword(new ChangePasswordRequest("Old", "New"), CancellationToken.None));
        ex.ErrorCode.Should().Be(ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task GetStaffUsers_WhenCalled_ShouldReturn200Ok()
    {
        var staffList = new List<StaffUserResult>
        {
            new(Guid.NewGuid(), "staff1@gmail.com", "Staff One", "0901234567", null, DateTime.UtcNow)
        };
        var pagedResult = new PagedStaffResultDto(staffList, 1, 6, 1, 1);

        _senderMock.Setup(s => s.Send(It.IsAny<GetStaffUsersQuery>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(pagedResult);

        var response = await _controller.GetStaffUsers(cancellationToken: CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task GetStaffUsers_AsManager_ShouldPassCallerUserIdAndManagerRole()
    {
        var managerClaims = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, _userId.ToString()),
            new Claim(ClaimTypes.Role, Roles.Manager)
        }, "mock_auth"));
        _controller.ControllerContext.HttpContext.User = managerClaims;

        var pagedResult = new PagedStaffResultDto([], 1, 6, 0, 0);
        _senderMock.Setup(s => s.Send(
                It.Is<GetStaffUsersQuery>(q => q.CallerUserId == _userId && q.CallerRole == Roles.Manager),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedResult);

        var response = await _controller.GetStaffUsers(cancellationToken: CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
        _senderMock.Verify(s => s.Send(
            It.Is<GetStaffUsersQuery>(q => q.CallerUserId == _userId && q.CallerRole == Roles.Manager),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetStaffUsers_AsManagerWithoutUserId_ShouldThrowUnauthorized()
    {
        var managerNoIdClaims = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, Roles.Manager)
        }, "mock_auth"));
        _controller.ControllerContext.HttpContext.User = managerNoIdClaims;

        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            _controller.GetStaffUsers(cancellationToken: CancellationToken.None));
        ex.ErrorCode.Should().Be(ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task GetStaffUsers_AsAdmin_ShouldPassAdminRole()
    {
        var adminClaims = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, _userId.ToString()),
            new Claim(ClaimTypes.Role, Roles.Admin)
        }, "mock_auth"));
        _controller.ControllerContext.HttpContext.User = adminClaims;

        var pagedResult = new PagedStaffResultDto([], 1, 6, 0, 0);
        _senderMock.Setup(s => s.Send(
                It.Is<GetStaffUsersQuery>(q => q.CallerUserId == _userId && q.CallerRole == Roles.Admin),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedResult);

        var response = await _controller.GetStaffUsers(cancellationToken: CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task UpdateStaffProfile_AsManager_ShouldSendRequiredRoleStaffAndReturn200Ok()
    {
        var staffId = Guid.NewGuid();
        var managerClaims = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, _userId.ToString()),
            new Claim(ClaimTypes.Role, "Manager")
        }, "mock_auth"));
        _controller.ControllerContext.HttpContext.User = managerClaims;

        var request = new UpdateStaffProfileRequest("Staff Updated", "0911222333", "newstaff@gmail.com");
        var profileResult = new UserProfileResult(staffId, "newstaff@gmail.com", "Staff Updated", "0911222333", "Staff", null, DateTime.UtcNow, true);

        _senderMock.Setup(s => s.Send(It.Is<UpdateProfileCommand>(c => c.UserId == staffId && c.RequiredRole == "Staff" && c.Email == "newstaff@gmail.com" && c.ActingManagerUserId == _userId), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(profileResult);

        var response = await _controller.UpdateStaffProfile(staffId, request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var data = JsonDocument.Parse(JsonSerializer.Serialize(okResult.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)))
            .RootElement.GetProperty("data");
        data.GetProperty("userId").GetGuid().Should().Be(staffId);
        data.TryGetProperty("passwordLastChanged", out _).Should().BeFalse();
        data.TryGetProperty("isVneidVerified", out _).Should().BeFalse();
        data.TryGetProperty("email", out _).Should().BeFalse();
        data.TryGetProperty("fullName", out _).Should().BeFalse();
        data.TryGetProperty("phoneNumber", out _).Should().BeFalse();
        data.TryGetProperty("roleName", out _).Should().BeFalse();
        data.TryGetProperty("avatarUrl", out _).Should().BeFalse();
    }

    [Fact]
    public async Task UpdateStaffProfile_AsAdmin_ShouldStillRequireStaffRoleWithoutLotScope()
    {
        var staffId = Guid.NewGuid();
        var adminClaims = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, _userId.ToString()),
            new Claim(ClaimTypes.Role, "Admin")
        }, "mock_auth"));
        _controller.ControllerContext.HttpContext.User = adminClaims;

        var request = new UpdateStaffProfileRequest("Admin Target", "0911222333", null);
        var profileResult = new UserProfileResult(staffId, "admintarget@gmail.com", "Admin Target", "0911222333", "Manager", null);

        _senderMock.Setup(s => s.Send(It.Is<UpdateProfileCommand>(c => c.UserId == staffId && c.RequiredRole == "Staff" && c.ActingManagerUserId == null), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(profileResult);

        var response = await _controller.UpdateStaffProfile(staffId, request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }
}
