using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class LoginHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IPasswordHasher> _hasherMock = new();
    private readonly Mock<IAuthTokenIssuer> _tokenIssuerMock = new();
    private readonly LoginHandler _handler;

    public LoginHandlerTests()
    {
        _handler = new LoginHandler(_userRepoMock.Object, _hasherMock.Object, _tokenIssuerMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValidCredentials_ShouldIssueToken()
    {
        // Arrange
        var user = User.Create("user@gmail.com", "hashed_pwd", "User One", null, Roles.UserId);
        user.MarkEmailAsVerified();

        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("ValidPass1!", "hashed_pwd")).Returns(true);

        var expectedResult = new LoginResult("access_token", "refresh_token", "Bearer", 900, new UserDto(user.UserId, user.Email, user.FullName, Roles.User));
        _tokenIssuerMock.Setup(t => t.IssueAsync(user, "127.0.0.1", "Chrome", It.IsAny<CancellationToken>()))
                         .ReturnsAsync(expectedResult);

        var command = new LoginCommand("user@gmail.com", "ValidPass1!", "127.0.0.1", "Chrome");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().Be(expectedResult);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldThrowInvalidCredentials()
    {
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var command = new LoginCommand("unknown@gmail.com", "Pass123!", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.InvalidCredentials);
    }

    [Fact]
    public async Task Handle_WhenUserHasNoPassword_ShouldThrowGenericInvalidCredentials()
    {
        var user = User.CreateFromGoogle("google@gmail.com", "Google User", null, "sub-123", Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("google@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var command = new LoginCommand("google@gmail.com", "AnyPass123!", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        var ex = await act.Should().ThrowAsync<UnauthorizedException>()
                 .WithMessage(AuthMessages.InvalidCredentials);
        ex.Which.ErrorCode.Should().Be(ErrorCodes.InvalidCredentials);
    }

    [Fact]
    public async Task Handle_WhenPasswordIncorrect_ShouldThrowInvalidCredentials()
    {
        var user = User.Create("user@gmail.com", "hashed_pwd", "User One", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("WrongPass", "hashed_pwd")).Returns(false);

        var command = new LoginCommand("user@gmail.com", "WrongPass", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.InvalidCredentials);
    }

    [Fact]
    public async Task Handle_WhenAccountDeactivated_ShouldThrowAccountDeactivated()
    {
        var user = User.Create("user@gmail.com", "hashed_pwd", "User One", null, Roles.UserId);
        user.Deactivate(); // Status = false

        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("ValidPass", "hashed_pwd")).Returns(true);

        var command = new LoginCommand("user@gmail.com", "ValidPass", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.AccountDeactivated);
    }

    [Fact]
    public async Task Handle_WhenEmailNotVerified_ShouldThrowEmailNotVerified()
    {
        var user = User.Create("user@gmail.com", "hashed_pwd", "User One", null, Roles.UserId);
        // IsEmailVerified is false by default

        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("ValidPass", "hashed_pwd")).Returns(true);

        var command = new LoginCommand("user@gmail.com", "ValidPass", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.EmailNotVerified);
    }

    [Fact]
    public async Task Handle_WhenAccountLockedOut_ShouldThrowLockedOutException()
    {
        var lockoutMock = new Mock<IAccountLockoutService>();
        lockoutMock.Setup(l => l.IsLockedOutAsync("locked@gmail.com", It.IsAny<CancellationToken>()))
                   .ReturnsAsync(true);

        var handler = new LoginHandler(_userRepoMock.Object, _hasherMock.Object, _tokenIssuerMock.Object, lockoutMock.Object);
        var command = new LoginCommand("locked@gmail.com", "ValidPass1!", null, null);

        Func<Task> act = async () => await handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.AccountLocked);
    }

    [Fact]
    public async Task Handle_WhenUserHasNoPassword_WithLockoutService_ShouldRecordFailedAttempt()
    {
        var lockoutMock = new Mock<IAccountLockoutService>();
        var user = User.CreateFromGoogle("google@gmail.com", "Google User", null, "sub-123", Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("google@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var handler = new LoginHandler(_userRepoMock.Object, _hasherMock.Object, _tokenIssuerMock.Object, lockoutMock.Object);

        Func<Task> act = async () => await handler.Handle(new LoginCommand("google@gmail.com", "Pass123!", null, null), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>().WithMessage(AuthMessages.InvalidCredentials);
        lockoutMock.Verify(l => l.RecordFailedAttemptAsync("google@gmail.com", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_WithLockoutService_ShouldRecordFailedAttempt()
    {
        var lockoutMock = new Mock<IAccountLockoutService>();
        _userRepoMock.Setup(r => r.GetByEmailAsync("unknown@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var handler = new LoginHandler(_userRepoMock.Object, _hasherMock.Object, _tokenIssuerMock.Object, lockoutMock.Object);
        var command = new LoginCommand("unknown@gmail.com", "Pass123!", null, null);

        Func<Task> act = async () => await handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.InvalidCredentials);
        lockoutMock.Verify(l => l.RecordFailedAttemptAsync("unknown@gmail.com", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenPasswordIncorrect_ReachingLockoutThreshold_ShouldThrowLockoutException()
    {
        var lockoutMock = new Mock<IAccountLockoutService>();
        lockoutMock.Setup(l => l.RecordFailedAttemptAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                   .ReturnsAsync(true);

        var user = User.Create("user@gmail.com", "hashed_pwd", "User One", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("WrongPass", "hashed_pwd")).Returns(false);

        var handler = new LoginHandler(_userRepoMock.Object, _hasherMock.Object, _tokenIssuerMock.Object, lockoutMock.Object);
        var command = new LoginCommand("user@gmail.com", "WrongPass", null, null);

        Func<Task> act = async () => await handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.AccountLocked);
    }

    [Fact]
    public async Task Handle_WhenPasswordIncorrect_BelowLockoutThreshold_ShouldThrowInvalidCredentials()
    {
        var lockoutMock = new Mock<IAccountLockoutService>();
        lockoutMock.Setup(l => l.RecordFailedAttemptAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                   .ReturnsAsync(false);

        var user = User.Create("user@gmail.com", "hashed_pwd", "User One", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("WrongPass", "hashed_pwd")).Returns(false);

        var handler = new LoginHandler(_userRepoMock.Object, _hasherMock.Object, _tokenIssuerMock.Object, lockoutMock.Object);
        var command = new LoginCommand("user@gmail.com", "WrongPass", null, null);

        Func<Task> act = async () => await handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.InvalidCredentials);
    }

    [Fact]
    public async Task Handle_WhenValidCredentials_WithLockoutService_ShouldResetFailedAttempts()
    {
        var lockoutMock = new Mock<IAccountLockoutService>();
        var user = User.Create("user@gmail.com", "hashed_pwd", "User One", null, Roles.UserId);
        user.MarkEmailAsVerified();

        _userRepoMock.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _hasherMock.Setup(h => h.Verify("ValidPass1!", "hashed_pwd")).Returns(true);

        var expectedResult = new LoginResult("access_token", "refresh_token", "Bearer", 900, new UserDto(user.UserId, user.Email, user.FullName, Roles.User));
        _tokenIssuerMock.Setup(t => t.IssueAsync(user, "127.0.0.1", "Chrome", It.IsAny<CancellationToken>()))
                         .ReturnsAsync(expectedResult);

        var handler = new LoginHandler(_userRepoMock.Object, _hasherMock.Object, _tokenIssuerMock.Object, lockoutMock.Object);
        var command = new LoginCommand("user@gmail.com", "ValidPass1!", "127.0.0.1", "Chrome");

        var result = await handler.Handle(command, CancellationToken.None);

        result.Should().Be(expectedResult);
        lockoutMock.Verify(l => l.ResetFailedAttemptsAsync("user@gmail.com", It.IsAny<CancellationToken>()), Times.Once);
    }
}
