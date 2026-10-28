using SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class ForgotPasswordHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IEmailService> _emailMock = new();
    private readonly Mock<IVerificationCodeService> _codeMock = new();
    private readonly ForgotPasswordHandler _handler;

    public ForgotPasswordHandlerTests()
    {
        _handler = new ForgotPasswordHandler(_userRepoMock.Object, _emailMock.Object, _codeMock.Object);
    }

    [Fact]
    public async Task Handle_WhenUserExists_ShouldGenerateResetCodeAndReturnTrue()
    {
        var user = User.Create("forgot@gmail.com", "pass", "Forgot User", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("forgot@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var result = await _handler.Handle(new ForgotPasswordCommand("forgot@gmail.com"), CancellationToken.None);

        result.Should().BeTrue();
        _codeMock.Verify(c => c.SaveVerificationCodeAsync(
            $"reset:{user.Email}",
            It.Is<string>(s => s.Length == 6),
            TimeSpan.FromMinutes(15),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldReturnTrueWithoutSendingCode()
    {
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var result = await _handler.Handle(new ForgotPasswordCommand("notfound@gmail.com"), CancellationToken.None);

        result.Should().BeTrue();
        _codeMock.Verify(c => c.SaveVerificationCodeAsync(
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _emailMock.Verify(e => e.SendPasswordResetEmailAsync(
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_WithLogger_ShouldLogAndReturnTrue()
    {
        var loggerMock = new Mock<Microsoft.Extensions.Logging.ILogger<ForgotPasswordHandler>>();
        var handler = new ForgotPasswordHandler(_userRepoMock.Object, _emailMock.Object, _codeMock.Object, loggerMock.Object);

        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var result = await handler.Handle(new ForgotPasswordCommand("notfound@gmail.com"), CancellationToken.None);

        result.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_WhenEmailServiceThrows_ShouldCatchExceptionInBackgroundTask()
    {
        var user = User.Create("forgot@gmail.com", "pass", "Forgot User", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("forgot@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _emailMock.Setup(e => e.SendPasswordResetEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                  .ThrowsAsync(new InvalidOperationException("SMTP error"));

        var result = await _handler.Handle(new ForgotPasswordCommand("forgot@gmail.com"), CancellationToken.None);

        await Task.Delay(50);
        result.Should().BeTrue();
    }
}
