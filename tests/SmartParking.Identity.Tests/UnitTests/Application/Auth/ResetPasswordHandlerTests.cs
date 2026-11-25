using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class ResetPasswordHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IPasswordHasher> _hasherMock = new();
    private readonly Mock<IVerificationCodeService> _codeMock = new();
    private readonly ResetPasswordHandler _handler;

    public ResetPasswordHandlerTests()
    {
        _handler = new ResetPasswordHandler(_userRepoMock.Object, _hasherMock.Object, _codeMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValid_ShouldChangePasswordAndReturnTrue()
    {
        var user = User.Create("reset@gmail.com", "old_pass", "Name", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("reset@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _codeMock.Setup(c => c.ValidateAndConsumeCodeAsync($"reset:{user.Email}", "123456", It.IsAny<CancellationToken>()))
                 .ReturnsAsync(true);
        _hasherMock.Setup(h => h.Hash("NewPassword123!")).Returns("new_hash");

        var command = new ResetPasswordCommand("reset@gmail.com", "123456", "NewPassword123!", "NewPassword123!");

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().BeTrue();
        user.Password.Should().Be("new_hash");
        user.IsEmailVerified.Should().BeTrue();
        _userRepoMock.Verify(r => r.Update(user), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenPasswordMismatch_ShouldThrow()
    {
        var command = new ResetPasswordCommand("reset@gmail.com", "123456", "NewPassword123!", "MismatchPass123!");

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.ConfirmPasswordMismatch);
    }

    [Fact]
    public async Task Handle_WhenPasswordTooShort_ShouldThrow()
    {
        var command = new ResetPasswordCommand("reset@gmail.com", "123456", "short", "short");

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.PasswordMinLength);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldThrow()
    {
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var command = new ResetPasswordCommand("reset@gmail.com", "123456", "NewPassword123!", "NewPassword123!");

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.UserNotFound);
    }

    [Fact]
    public async Task Handle_WhenCodeInvalidOrExpired_ShouldThrow()
    {
        var user = User.Create("reset@gmail.com", "old_pass", "Name", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("reset@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _codeMock.Setup(c => c.ValidateAndConsumeCodeAsync($"reset:{user.Email}", "wrong", It.IsAny<CancellationToken>()))
                 .ReturnsAsync(false);

        var command = new ResetPasswordCommand("reset@gmail.com", "wrong", "NewPassword123!", "NewPassword123!");

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.VerificationCodeInvalidOrExpired);
    }
}
