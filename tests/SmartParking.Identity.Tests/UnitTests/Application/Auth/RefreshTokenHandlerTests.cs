using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Features.Auth.Commands.RefreshToken;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class RefreshTokenHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IUserSessionService> _sessionMock = new();
    private readonly Mock<IAuthTokenIssuer> _tokenIssuerMock = new();
    private readonly RefreshTokenHandler _handler;

    public RefreshTokenHandlerTests()
    {
        _handler = new RefreshTokenHandler(_userRepoMock.Object, _sessionMock.Object, _tokenIssuerMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValidRefreshToken_ShouldIssueNewToken()
    {
        var userId = Guid.NewGuid();
        var user = User.Create("user@gmail.com", "pass", "Name", null, Roles.UserId);

        _sessionMock.Setup(s => s.GetUserIdByRefreshTokenAsync("valid_refresh_token", It.IsAny<CancellationToken>()))
                    .ReturnsAsync(userId);
        _userRepoMock.Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var expectedResult = new LoginResult("new_acc", "new_ref", "Bearer", 900, new UserDto(user.UserId, user.Email, user.FullName, Roles.User));
        _tokenIssuerMock.Setup(t => t.IssueAsync(user, null, null, It.IsAny<CancellationToken>()))
                        .ReturnsAsync(expectedResult);

        var command = new RefreshTokenCommand("valid_refresh_token", null, null);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().Be(expectedResult);
    }

    [Fact]
    public async Task Handle_WhenTokenExpiredOrInvalid_ShouldThrowInvalidOperationException()
    {
        _sessionMock.Setup(s => s.GetUserIdByRefreshTokenAsync("expired_token", It.IsAny<CancellationToken>()))
                    .ReturnsAsync((Guid?)null);

        var command = new RefreshTokenCommand("expired_token", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.RefreshTokenInvalid);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldThrowUserNotFound()
    {
        var userId = Guid.NewGuid();
        _sessionMock.Setup(s => s.GetUserIdByRefreshTokenAsync("token", It.IsAny<CancellationToken>()))
                    .ReturnsAsync(userId);
        _userRepoMock.Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var command = new RefreshTokenCommand("token", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.UserNotFound);
    }

    [Fact]
    public async Task Handle_WhenUserDeactivated_ShouldThrowAccountDeactivated()
    {
        var userId = Guid.NewGuid();
        var user = User.Create("user@gmail.com", "pass", "Name", null, Roles.UserId);
        user.Deactivate();

        _sessionMock.Setup(s => s.GetUserIdByRefreshTokenAsync("token", It.IsAny<CancellationToken>()))
                    .ReturnsAsync(userId);
        _userRepoMock.Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var command = new RefreshTokenCommand("token", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.AccountDeactivated);
    }
}
