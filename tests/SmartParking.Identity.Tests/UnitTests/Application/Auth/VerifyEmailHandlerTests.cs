using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class VerifyEmailHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IVerificationCodeService> _codeMock = new();
    private readonly VerifyEmailHandler _handler;

    public VerifyEmailHandlerTests()
    {
        _handler = new VerifyEmailHandler(_userRepoMock.Object, _codeMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValidOtp_ShouldVerifyUserAndReturnTrue()
    {
        var user = User.Create("user@gmail.com", "pass", "User One", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _codeMock.Setup(c => c.ValidateAndConsumeCodeAsync(user.Email, "123456", It.IsAny<CancellationToken>()))
                 .ReturnsAsync(true);

        var result = await _handler.Handle(new VerifyEmailCommand("user@gmail.com", "123456"), CancellationToken.None);

        result.Should().BeTrue();
        user.IsEmailVerified.Should().BeTrue();
        _userRepoMock.Verify(r => r.Update(user), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldThrowUserNotFound()
    {
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        Func<Task> act = async () => await _handler.Handle(new VerifyEmailCommand("notfound@gmail.com", "123456"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.UserNotFound);
    }

    [Fact]
    public async Task Handle_WhenUserAlreadyVerified_ShouldThrowEmailAlreadyVerified()
    {
        var user = User.Create("user@gmail.com", "pass", "User One", null, Roles.UserId);
        user.MarkEmailAsVerified();

        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        Func<Task> act = async () => await _handler.Handle(new VerifyEmailCommand("user@gmail.com", "123456"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.EmailAlreadyVerified);
    }

    [Fact]
    public async Task Handle_WhenOtpInvalidOrExpired_ShouldThrowVerificationCodeInvalidOrExpired()
    {
        var user = User.Create("user@gmail.com", "pass", "User One", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _codeMock.Setup(c => c.ValidateAndConsumeCodeAsync(user.Email, "000000", It.IsAny<CancellationToken>()))
                 .ReturnsAsync(false);

        Func<Task> act = async () => await _handler.Handle(new VerifyEmailCommand("user@gmail.com", "000000"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.VerificationCodeInvalidOrExpired);
    }
}
