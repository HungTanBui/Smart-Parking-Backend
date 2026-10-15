using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Register;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class RegisterUserHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IRoleRepository> _roleRepoMock = new();
    private readonly Mock<IPasswordHasher> _hasherMock = new();
    private readonly Mock<IEmailService> _emailMock = new();
    private readonly Mock<IVerificationCodeService> _codeMock = new();
    private readonly RegisterUserHandler _handler;

    public RegisterUserHandlerTests()
    {
        _handler = new RegisterUserHandler(
            _userRepoMock.Object,
            _roleRepoMock.Object,
            _hasherMock.Object,
            _emailMock.Object,
            _codeMock.Object
        );
    }

    [Fact]
    public async Task Handle_WhenNewUser_ShouldCreateUserSaveOtpAndReturnResult()
    {
        // Arrange
        var command = new RegisterUserCommand("newuser@gmail.com", "Nguyen Van A", "Password123!", "Password123!");
        _userRepoMock.Setup(r => r.GetByEmailAsync("newuser@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);
        _roleRepoMock.Setup(r => r.GetByNameAsync(Roles.User, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(Role.Create(Roles.User, "User role", Roles.UserId));
        _hasherMock.Setup(h => h.Hash("Password123!")).Returns("hashed_pwd");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Email.Should().Be("newuser@gmail.com");
        result.FullName.Should().Be("Nguyen Van A");
        result.Role.Should().Be(Roles.User);
        result.IsEmailVerified.Should().BeFalse();

        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _codeMock.Verify(c => c.SaveVerificationCodeAsync(
            "newuser@gmail.com",
            It.Is<string>(s => s.Length == 6),
            TimeSpan.FromMinutes(15),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenExistingUserUnverified_ShouldAllowReRegistration()
    {
        // Arrange
        var command = new RegisterUserCommand("unverified@gmail.com", "Nguyen Van B", "Password123!", "Password123!");
        var existingUser = User.Create("unverified@gmail.com", "old_pwd", "Old Name", null, Roles.UserId);
        existingUser.IsEmailVerified.Should().BeFalse();

        _userRepoMock.Setup(r => r.GetByEmailAsync("unverified@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(existingUser);
        _hasherMock.Setup(h => h.Hash("Password123!")).Returns("new_hashed_pwd");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        existingUser.FullName.Should().Be("Nguyen Van B");
        existingUser.Password.Should().Be("new_hashed_pwd");
        _userRepoMock.Verify(r => r.Update(existingUser), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _codeMock.Verify(c => c.SaveVerificationCodeAsync(
            existingUser.Email,
            It.IsAny<string>(),
            TimeSpan.FromMinutes(15),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenExistingUserAlreadyVerified_ShouldThrowEmailAlreadyInUse()
    {
        // Arrange
        var command = new RegisterUserCommand("verified@gmail.com", "Nguyen Van C", "Password123!", "Password123!");
        var existingUser = User.Create("verified@gmail.com", "pwd", "Verified Name", null, Roles.UserId);
        existingUser.MarkEmailAsVerified();

        _userRepoMock.Setup(r => r.GetByEmailAsync("verified@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(existingUser);

        // Act
        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.EmailAlreadyInUse);
    }

    [Fact]
    public async Task Handle_WhenDefaultRoleNotFound_ShouldThrowDefaultRoleNotFound()
    {
        // Arrange
        var command = new RegisterUserCommand("norole@gmail.com", "Nguyen Van D", "Password123!", "Password123!");
        _userRepoMock.Setup(r => r.GetByEmailAsync("norole@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);
        _roleRepoMock.Setup(r => r.GetByNameAsync(Roles.User, It.IsAny<CancellationToken>()))
                     .ReturnsAsync((Role?)null);

        // Act
        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.DefaultRoleNotFound);
    }
}
