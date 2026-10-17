using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.Controllers;
using SmartParking.Identity.API.DTOs;
using SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;
using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;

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

        var response = await _controller.GetProfile(CancellationToken.None);

        var unauthResult = response as UnauthorizedObjectResult;
        unauthResult.Should().NotBeNull();
        unauthResult!.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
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

        var response = await _controller.UpdateProfile(new UpdateProfileRequest("Name", null, null, false), CancellationToken.None);

        var unauthResult = response as UnauthorizedObjectResult;
        unauthResult.Should().NotBeNull();
        unauthResult!.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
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

        var response = await _controller.ChangePassword(new ChangePasswordRequest("Old", "New"), CancellationToken.None);

        var unauthResult = response as UnauthorizedObjectResult;
        unauthResult.Should().NotBeNull();
        unauthResult!.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
    }
}
