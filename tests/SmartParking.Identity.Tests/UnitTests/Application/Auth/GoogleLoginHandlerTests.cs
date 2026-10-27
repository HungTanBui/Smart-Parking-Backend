using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.GoogleLogin;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class GoogleLoginHandlerTests
{
    private readonly Mock<IGoogleTokenValidator> _validatorMock = new();
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IAuthTokenIssuer> _tokenIssuerMock = new();
    private readonly GoogleLoginHandler _handler;

    public GoogleLoginHandlerTests()
    {
        _handler = new GoogleLoginHandler(_validatorMock.Object, _userRepoMock.Object, _tokenIssuerMock.Object);
    }

    [Fact]
    public async Task Handle_WhenGoogleEmailNotVerified_ShouldThrowGoogleEmailNotVerified()
    {
        _validatorMock.Setup(v => v.ValidateAsync("invalid-token", It.IsAny<CancellationToken>()))
                      .ReturnsAsync(new GoogleUserInfo("sub-1", "user@gmail.com", false, "Name", null));

        var command = new GoogleLoginCommand("invalid-token", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.GoogleEmailNotVerified);
    }

    [Fact]
    public async Task Handle_WhenNewGoogleUser_ShouldCreateUserAndIssueToken()
    {
        _validatorMock.Setup(v => v.ValidateAsync("valid-token", It.IsAny<CancellationToken>()))
                      .ReturnsAsync(new GoogleUserInfo("sub-new", "new@gmail.com", true, "New User", "https://pic.png"));

        _userRepoMock.Setup(r => r.GetByGoogleSubjectAsync("sub-new", It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);
        _userRepoMock.Setup(r => r.GetByEmailAsync("new@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var expectedResult = new LoginResult("acc", "ref", "Bearer", 900, new UserDto(Guid.NewGuid(), "new@gmail.com", "New User", Roles.User));
        _tokenIssuerMock.Setup(t => t.IssueAsync(It.IsAny<User>(), null, null, It.IsAny<CancellationToken>()))
                        .ReturnsAsync(expectedResult);

        var command = new GoogleLoginCommand("valid-token", null, null);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().Be(expectedResult);
        _userRepoMock.Verify(r => r.AddAsync(It.Is<User>(u => u.Email == "new@gmail.com" && u.GoogleSubject == "sub-new"), It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenExistingUserSameEmail_ShouldLinkGoogleAndIssueToken()
    {
        _validatorMock.Setup(v => v.ValidateAsync("valid-token", It.IsAny<CancellationToken>()))
                      .ReturnsAsync(new GoogleUserInfo("sub-link", "link@gmail.com", true, "Link User", "https://pic.png"));

        var existingUser = User.Create("link@gmail.com", "pass", "Link User", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByGoogleSubjectAsync("sub-link", It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);
        _userRepoMock.Setup(r => r.GetByEmailAsync("link@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(existingUser);

        var expectedResult = new LoginResult("acc", "ref", "Bearer", 900, new UserDto(existingUser.UserId, existingUser.Email, existingUser.FullName, Roles.User));
        _tokenIssuerMock.Setup(t => t.IssueAsync(existingUser, null, null, It.IsAny<CancellationToken>()))
                        .ReturnsAsync(expectedResult);

        var command = new GoogleLoginCommand("valid-token", null, null);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().Be(expectedResult);
        existingUser.GoogleSubject.Should().Be("sub-link");
        existingUser.IsEmailVerified.Should().BeTrue();
        _userRepoMock.Verify(r => r.Update(existingUser), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenExistingUserDeactivated_ShouldThrowAccountDeactivated()
    {
        _validatorMock.Setup(v => v.ValidateAsync("valid-token", It.IsAny<CancellationToken>()))
                      .ReturnsAsync(new GoogleUserInfo("sub-locked", "locked@gmail.com", true, "Locked User", null));

        var existingUser = User.Create("locked@gmail.com", "pass", "Locked User", null, Roles.UserId);
        existingUser.Deactivate();

        _userRepoMock.Setup(r => r.GetByGoogleSubjectAsync("sub-locked", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(existingUser);

        var command = new GoogleLoginCommand("valid-token", null, null);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.AccountDeactivated);
    }
}
