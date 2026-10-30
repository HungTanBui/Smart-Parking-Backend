using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Users;

public class ChangePasswordHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IPasswordHasher> _hasherMock = new();
    private readonly Mock<IUserSessionService> _sessionMock = new();
    private readonly ChangePasswordHandler _handler;

    public ChangePasswordHandlerTests()
    {
        _handler = new ChangePasswordHandler(_userRepoMock.Object, _hasherMock.Object, _sessionMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValid_ShouldUpdatePasswordRevokeSessionAndReturnTrue()
    {
        var user = User.Create("user@gmail.com", "old_hash", "Name", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("OldPass123!", "old_hash")).Returns(true);
        _hasherMock.Setup(h => h.Hash("NewPass123!")).Returns("new_hash");

        var command = new ChangePasswordCommand(user.UserId, "OldPass123!", "NewPass123!");

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().BeTrue();
        user.Password.Should().Be("new_hash");
        _userRepoMock.Verify(r => r.Update(user), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _sessionMock.Verify(s => s.RevokeSessionAsync(user.UserId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldThrowNotFoundException()
    {
        var userId = Guid.NewGuid();
        _userRepoMock.Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var command = new ChangePasswordCommand(userId, "OldPass", "NewPass");

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
                 .WithMessage(AuthMessages.UserNotFound);
    }

    [Fact]
    public async Task Handle_WhenUserHasNoPassword_ShouldThrowChangePasswordNotSet()
    {
        var user = User.CreateFromGoogle("google@gmail.com", "Google", null, "sub", Roles.UserId);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var command = new ChangePasswordCommand(user.UserId, "OldPass", "NewPass");

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.ChangePasswordNotSet);
    }

    [Fact]
    public async Task Handle_WhenOldPasswordIncorrect_ShouldThrowInvalidOperationException()
    {
        var user = User.Create("user@gmail.com", "old_hash", "Name", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("WrongOldPass", "old_hash")).Returns(false);

        var command = new ChangePasswordCommand(user.UserId, "WrongOldPass", "NewPass");

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(UserMessages.CurrentPasswordIncorrect);
    }
}
