using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.Controllers;
using SmartParking.Identity.API.DTOs;
using SmartParking.Identity.Application.Features.Auth.Commands.GoogleLogin;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Features.Auth.Commands.Logout;
using SmartParking.Identity.Application.Features.Auth.Commands.RefreshToken;
using SmartParking.Identity.Application.Features.Auth.Commands.Register;
using SmartParking.Identity.Application.Features.Auth.Commands.ResendCode;
using SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;
using SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword;
using SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode;
using SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword;
using SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin;

namespace SmartParking.Identity.Tests.UnitTests.API;

public class AuthControllerTests
{
    private static JsonElement DataJson(object? apiResponse) =>
        JsonDocument.Parse(JsonSerializer.Serialize(apiResponse, new JsonSerializerOptions(JsonSerializerDefaults.Web))).RootElement.GetProperty("data");

    private readonly Mock<ISender> _senderMock = new();
    private readonly AuthController _controller;

    public AuthControllerTests()
    {
        _controller = new AuthController(_senderMock.Object);
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
    }

    [Fact]
    public async Task Register_WhenValid_ShouldReturn201Created()
    {
        var request = new RegisterRequest("test@gmail.com", "Nguyen Van A", "Pass123!", "Pass123!");
        var resultDto = new RegisterUserResult(Guid.NewGuid(), request.Email, request.FullName, "User", false);

        _senderMock.Setup(s => s.Send(It.IsAny<RegisterUserCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(resultDto);

        var response = await _controller.Register(request, CancellationToken.None);

        var objectResult = response as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status201Created);
        var data = DataJson(objectResult.Value);
        data.TryGetProperty("role", out _).Should().BeFalse();
        data.TryGetProperty("isEmailVerified", out _).Should().BeFalse();
        data.TryGetProperty("email", out _).Should().BeFalse();
        data.TryGetProperty("fullName", out _).Should().BeFalse();
        data.GetProperty("userId").GetGuid().Should().Be(resultDto.UserId);
    }

    [Fact]
    public async Task VneidLogin_WhenSignedIn_ShouldOmitTicketFields()
    {
        var login = new LoginResult("acc_token", "ref_token", new UserDto(Guid.NewGuid(), "test@gmail.com", "Test User", "User"));
        _senderMock.Setup(s => s.Send(It.IsAny<VneidLoginCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(new VneidLoginResult(login, null));

        var response = await _controller.VneidLogin(new VneidLoginRequest("code", "verifier", "uri", "nonce", null, null), CancellationToken.None);

        var data = DataJson(response.Should().BeOfType<OkObjectResult>().Subject.Value);
        data.TryGetProperty("ticket", out _).Should().BeFalse();
        data.TryGetProperty("ticketExpiresAt", out _).Should().BeFalse();
        data.TryGetProperty("emailCodeSent", out _).Should().BeFalse();
        var loginJson = data.GetProperty("login");
        loginJson.GetProperty("accessToken").GetString().Should().Be("acc_token");
        loginJson.TryGetProperty("tokenType", out _).Should().BeFalse();
        loginJson.TryGetProperty("expiresIn", out _).Should().BeFalse();
        loginJson.GetProperty("user").TryGetProperty("avatarUrl", out _).Should().BeFalse();
    }

    [Fact]
    public async Task VneidLogin_WhenEmailRequired_ShouldKeepTicketFields()
    {
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(10);
        _senderMock.Setup(s => s.Send(It.IsAny<VneidLoginCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(new VneidLoginResult(null, "ticket-1", false, expiresAt));

        var response = await _controller.VneidLogin(new VneidLoginRequest("code", "verifier", "uri", "nonce", null, null), CancellationToken.None);

        var data = DataJson(response.Should().BeOfType<OkObjectResult>().Subject.Value);
        data.GetProperty("requiresEmail").GetBoolean().Should().BeTrue();
        data.GetProperty("ticket").GetString().Should().Be("ticket-1");
        data.GetProperty("emailCodeSent").GetBoolean().Should().BeFalse();
        data.TryGetProperty("ticketExpiresAt", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Login_WhenValid_ShouldReturn200Ok()
    {
        var request = new LoginRequest("test@gmail.com", "Pass123!");
        var loginResult = new LoginResult("acc_token", "ref_token", new UserDto(Guid.NewGuid(), "test@gmail.com", "Test User", "User"));

        _senderMock.Setup(s => s.Send(It.IsAny<LoginCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(loginResult);

        var response = await _controller.Login(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
        var data = DataJson(okResult.Value);
        data.TryGetProperty("tokenType", out _).Should().BeFalse();
        data.TryGetProperty("expiresIn", out _).Should().BeFalse();
        data.GetProperty("user").TryGetProperty("avatarUrl", out _).Should().BeFalse();
    }

    [Fact]
    public async Task GoogleLogin_WhenValid_ShouldReturn200Ok()
    {
        var request = new GoogleLoginRequest("id_token_123");
        var loginResult = new LoginResult("acc_token", "ref_token", new UserDto(Guid.NewGuid(), "test@gmail.com", "Test User", "User"));

        _senderMock.Setup(s => s.Send(It.IsAny<GoogleLoginCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(loginResult);

        var response = await _controller.GoogleLogin(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task RefreshToken_WhenValid_ShouldReturn200Ok()
    {
        var request = new RefreshTokenRequest("ref_token_123");
        var loginResult = new LoginResult("acc_new", "ref_new", new UserDto(Guid.NewGuid(), "test@gmail.com", "Test User", "User"));

        _senderMock.Setup(s => s.Send(It.IsAny<RefreshTokenCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(loginResult);

        var response = await _controller.RefreshToken(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Logout_WhenValid_ShouldReturn200Ok()
    {
        var userId = Guid.NewGuid();
        _controller.ControllerContext.HttpContext.User = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(new[]
            {
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString())
            }, "mock"));

        _senderMock.Setup(s => s.Send(It.IsAny<LogoutCommand>(), It.IsAny<CancellationToken>()))
                   .Returns(Task.CompletedTask);

        var response = await _controller.Logout(CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task VerifyEmail_WhenValid_ShouldReturn200Ok()
    {
        var request = new VerifyEmailRequest("test@gmail.com", "123456");
        _senderMock.Setup(s => s.Send(It.IsAny<VerifyEmailCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(true);

        var response = await _controller.VerifyEmail(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task ResendCode_WhenValid_ShouldReturn200Ok()
    {
        var request = new ResendCodeRequest("test@gmail.com");
        _senderMock.Setup(s => s.Send(It.IsAny<ResendCodeCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(true);

        var response = await _controller.ResendCode(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task ForgotPassword_WhenValid_ShouldReturn200Ok()
    {
        var request = new ForgotPasswordRequest("test@gmail.com");
        _senderMock.Setup(s => s.Send(It.IsAny<ForgotPasswordCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(true);

        var response = await _controller.ForgotPassword(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task VerifyResetCode_WhenValid_ShouldReturn200Ok()
    {
        var request = new VerifyResetCodeRequest("test@gmail.com", "654321");
        _senderMock.Setup(s => s.Send(It.IsAny<VerifyResetCodeCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(true);

        var response = await _controller.VerifyResetCode(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task ResetPassword_WhenValid_ShouldReturn200Ok()
    {
        var request = new ResetPasswordRequest("test@gmail.com", "654321", "NewPass123!", "NewPass123!");
        _senderMock.Setup(s => s.Send(It.IsAny<ResetPasswordCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(true);

        var response = await _controller.ResetPassword(request, CancellationToken.None);

        var okResult = response as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);
    }
}
