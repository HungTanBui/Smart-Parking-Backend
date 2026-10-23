using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class VneidLoginHandlerTests
{
    private readonly Mock<IVneidClient> _clientMock = new();
    private readonly Mock<IVneidPendingStore> _storeMock = new();
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IAuthTokenIssuer> _tokenIssuerMock = new();
    private readonly VneidLoginHandler _handler;
    private readonly LoginResult _issued = new("acc", "ref", "Bearer", 3600, new UserDto(Guid.NewGuid(), "x@gmail.com", "X", Roles.User));

    private static readonly VneidLoginCommand CodeCommand = new("code-1", "verifier", "http://app/cb", "nonce-1");

    public VneidLoginHandlerTests()
    {
        _handler = new VneidLoginHandler(_clientMock.Object, _storeMock.Object, _userRepoMock.Object, _tokenIssuerMock.Object);
        _tokenIssuerMock.Setup(t => t.IssueAsync(It.IsAny<User>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync(_issued);
    }

    private void VneidReturns(VneidUserInfo info) =>
        _clientMock.Setup(c => c.ExchangeCodeAsync("code-1", "verifier", "http://app/cb", "nonce-1", It.IsAny<CancellationToken>()))
                   .ReturnsAsync(info);

    [Fact]
    public async Task Handle_WhenSubjectAlreadyLinked_ShouldIssueTokenForThatUser()
    {
        // Arrange
        var user = User.CreateFromVneid("a@gmail.com", "An", "0912", "sub-1", Roles.UserId, emailVerified: true);
        VneidReturns(new VneidUserInfo("sub-1", "An", "0912", "a@gmail.com", null));
        _userRepoMock.Setup(r => r.GetByVneidSubjectAsync("sub-1", It.IsAny<CancellationToken>())).ReturnsAsync(user);

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.Login.Should().Be(_issued);
        result.RequiresEmail.Should().BeFalse();
        _tokenIssuerMock.Verify(t => t.IssueAsync(user, null, null, It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenNewCitizenWithEmail_ShouldCreateVerifiedUser()
    {
        // Arrange
        VneidReturns(new VneidUserInfo("sub-new", " Nguyen Van An ", "0912345678", "An@Gmail.com", "1999-05-12"));

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.Login.Should().Be(_issued);
        _userRepoMock.Verify(r => r.AddAsync(It.Is<User>(u =>
            u.Email == "an@gmail.com" && u.FullName == "Nguyen Van An" && u.PhoneNumber == "0912345678" &&
            u.VneidSubject == "sub-new" && u.IsVneidVerified && u.IsEmailVerified), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenExistingAccountHasVneidEmail_ShouldLinkIt()
    {
        // Arrange
        var existing = User.Create("an@gmail.com", "hash", "An", null, Roles.UserId);
        VneidReturns(new VneidUserInfo("sub-2", "An", "0912", "an@gmail.com", null));
        _userRepoMock.Setup(r => r.GetByEmailAsync("an@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        existing.VneidSubject.Should().Be("sub-2");
        existing.IsVneidVerified.Should().BeTrue();
        existing.PhoneNumber.Should().Be("0912");
        _userRepoMock.Verify(r => r.Update(existing), Times.Once);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenExistingAccountHasVneidPhone_ShouldLinkIt()
    {
        // Arrange
        var existing = User.Create("b@gmail.com", "hash", "Binh", "0987654321", Roles.UserId);
        VneidReturns(new VneidUserInfo("sub-3", "Binh", "0987654321", null, null));
        _userRepoMock.Setup(r => r.GetByPhoneNumberAsync("0987654321", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        existing.VneidSubject.Should().Be("sub-3");
        _tokenIssuerMock.Verify(t => t.IssueAsync(existing, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenMatchedAccountIsDeactivated_ShouldThrowAndNotLink()
    {
        // Arrange
        var existing = User.Create("an@gmail.com", "hash", "An", null, Roles.UserId);
        existing.Deactivate();
        VneidReturns(new VneidUserInfo("sub-4", "An", null, "an@gmail.com", null));
        _userRepoMock.Setup(r => r.GetByEmailAsync("an@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        var act = () => _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.AccountDeactivated);
        existing.VneidSubject.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenMatchedAccountHasAnotherVneid_ShouldThrow()
    {
        // Arrange
        var existing = User.CreateFromVneid("an@gmail.com", "An", null, "other-sub", Roles.UserId, emailVerified: true);
        VneidReturns(new VneidUserInfo("sub-5", "An", null, "an@gmail.com", null));
        _userRepoMock.Setup(r => r.GetByEmailAsync("an@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        var act = () => _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidAlreadyLinked);
        existing.VneidSubject.Should().Be("other-sub");
    }

    [Fact]
    public async Task Handle_WhenLinkedUserIsDeactivated_ShouldThrow()
    {
        // Arrange
        var user = User.CreateFromVneid("a@gmail.com", "An", null, "sub-6", Roles.UserId, emailVerified: true);
        user.Deactivate();
        VneidReturns(new VneidUserInfo("sub-6", "An", null, "a@gmail.com", null));
        _userRepoMock.Setup(r => r.GetByVneidSubjectAsync("sub-6", It.IsAny<CancellationToken>())).ReturnsAsync(user);

        // Act
        var act = () => _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.AccountDeactivated);
    }

    [Fact]
    public async Task Handle_WhenNewCitizenWithoutEmail_ShouldReturnTicketInsteadOfCreating()
    {
        // Arrange
        var info = new VneidUserInfo("sub-7", "Binh", "0900", null, null);
        VneidReturns(info);
        _storeMock.Setup(s => s.SaveAsync(info, It.IsAny<CancellationToken>())).ReturnsAsync("ticket-7");

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.RequiresEmail.Should().BeTrue();
        result.EmailTicket.Should().Be("ticket-7");
        result.Login.Should().BeNull();
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithTicketAndEmail_ShouldCreateUserWithUnverifiedEmail()
    {
        // Arrange
        _storeMock.Setup(s => s.TakeAsync("ticket-8", It.IsAny<CancellationToken>()))
                  .ReturnsAsync(new VneidUserInfo("sub-8", "Binh", "0900", null, null));
        var command = new VneidLoginCommand(null, null, null, null, "ticket-8", " Binh@Gmail.com ");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Login.Should().Be(_issued);
        _clientMock.Verify(c => c.ExchangeCodeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _userRepoMock.Verify(r => r.AddAsync(It.Is<User>(u =>
            u.Email == "binh@gmail.com" && u.VneidSubject == "sub-8" && !u.IsEmailVerified), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithTicketAndEmailOfAnotherAccount_ShouldNotLinkThatAccount()
    {
        // Arrange: a typed email is not proof of ownership, so it must never take over an account
        var victim = User.Create("victim@gmail.com", "hash", "Victim", null, Roles.UserId);
        _storeMock.Setup(s => s.TakeAsync("ticket-9", It.IsAny<CancellationToken>()))
                  .ReturnsAsync(new VneidUserInfo("sub-9", "Attacker", null, null, null));
        _userRepoMock.Setup(r => r.GetByEmailAsync("victim@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(victim);
        _userRepoMock.Setup(r => r.ExistsByEmailAsync("victim@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var command = new VneidLoginCommand(null, null, null, null, "ticket-9", "victim@gmail.com");

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidEmailTaken);
        victim.VneidSubject.Should().BeNull();
        _tokenIssuerMock.Verify(t => t.IssueAsync(It.IsAny<User>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithExpiredTicket_ShouldThrow()
    {
        // Arrange
        _storeMock.Setup(s => s.TakeAsync("old", It.IsAny<CancellationToken>())).ReturnsAsync((VneidUserInfo?)null);

        // Act
        var act = () => _handler.Handle(new VneidLoginCommand(null, null, null, null, "old", "a@gmail.com"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidTicketExpired);
    }

    [Theory]
    [InlineData(null, "v", "http://app/cb", "n", null, null, false)]
    [InlineData("c", "v", "http://app/cb", "n", null, null, true)]
    [InlineData(null, null, null, null, "t", "a@gmail.com", true)]
    [InlineData(null, null, null, null, "t", "not-an-email", false)]
    [InlineData(null, null, null, null, "t", null, false)]
    public void Validator_ShouldRequireCodeFieldsOrTicketWithEmail(
        string? code, string? verifier, string? redirect, string? nonce, string? ticket, string? email, bool valid)
    {
        // Act
        var result = new VneidLoginCommandValidator().Validate(new VneidLoginCommand(code, verifier, redirect, nonce, ticket, email));

        // Assert
        result.IsValid.Should().Be(valid);
    }
}
