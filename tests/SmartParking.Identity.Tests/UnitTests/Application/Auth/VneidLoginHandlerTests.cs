using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class VneidLoginHandlerTests
{
    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 10, 23, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Mock<IVneidClient> _clientMock = new();
    private readonly Mock<IVneidPendingStore> _storeMock = new();
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IAuthTokenIssuer> _tokenIssuerMock = new();
    private readonly Mock<IEmailService> _emailMock = new();
    private readonly ManualTime _time = new();
    private readonly VneidLoginHandler _handler;
    private readonly LoginResult _issued = new("acc", "ref", "Bearer", 3600, new UserDto(Guid.NewGuid(), "x@gmail.com", "X", Roles.User));
    private VneidPendingLogin? _savedPending;

    private static readonly VneidLoginCommand CodeCommand = new("code-1", "verifier", "http://app/cb", "nonce-1");
    private static readonly VneidUserInfo Citizen = new("sub-1", "Trần Thị Bình", "0987654321", null, "2000-08-21");

    public VneidLoginHandlerTests()
    {
        _handler = new VneidLoginHandler(_clientMock.Object, _storeMock.Object, _userRepoMock.Object,
            _tokenIssuerMock.Object, _emailMock.Object, _time);
        _tokenIssuerMock.Setup(t => t.IssueAsync(It.IsAny<User>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync(_issued);
        _storeMock.Setup(s => s.UpdateAsync("t-1", It.IsAny<VneidPendingLogin>(), It.IsAny<CancellationToken>()))
                  .Callback<string, VneidPendingLogin, CancellationToken>((_, p, _) => _savedPending = p)
                  .Returns(Task.CompletedTask);
    }

    private void VneidReturns(VneidUserInfo info) =>
        _clientMock.Setup(c => c.ExchangeCodeAsync("code-1", "verifier", "http://app/cb", "nonce-1", It.IsAny<CancellationToken>()))
                   .ReturnsAsync(info);

    private void PendingIs(VneidPendingLogin pending) =>
        _storeMock.Setup(s => s.GetAsync("t-1", It.IsAny<CancellationToken>())).ReturnsAsync(pending);

    private VneidPendingLogin CodeSentTo(string email, string code = "123456", int failed = 0) =>
        new(Citizen, email, code, _time.Now.AddMinutes(10), _time.Now, failed);

    private static VneidLoginCommand Ticket(string email, string? code = null) =>
        new(null, null, null, null, "t-1", email, code);

    [Fact]
    public async Task Handle_WhenSubjectAlreadyLinked_ShouldIssueTokenForThatUser()
    {
        // Arrange
        var user = User.CreateFromVneid("a@gmail.com", "An", "0912", "sub-1", Roles.UserId, emailVerified: true);
        VneidReturns(Citizen);
        _userRepoMock.Setup(r => r.GetByVneidSubjectAsync("sub-1", It.IsAny<CancellationToken>())).ReturnsAsync(user);

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.Login.Should().Be(_issued);
        result.RequiresEmail.Should().BeFalse();
        _storeMock.Verify(s => s.CreateAsync(It.IsAny<VneidUserInfo>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenNewCitizenWithoutEmail_ShouldAskToSetUpEmail()
    {
        // Arrange
        VneidReturns(Citizen);
        _storeMock.Setup(s => s.CreateAsync(Citizen, It.IsAny<CancellationToken>())).ReturnsAsync("t-1");

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.RequiresEmail.Should().BeTrue();
        result.EmailTicket.Should().Be("t-1");
        result.EmailCodeSent.Should().BeFalse();
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenVneidProvidesEmail_ShouldCreateVerifiedUserDirectly()
    {
        // Arrange (a real provider may send an email claim)
        VneidReturns(Citizen with { Email = "Binh@Gmail.com" });

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.Login.Should().Be(_issued);
        _userRepoMock.Verify(r => r.AddAsync(It.Is<User>(u =>
            u.Email == "binh@gmail.com" && u.IsEmailVerified && u.VneidSubject == "sub-1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenExistingAccountHasVneidPhone_ShouldLinkIt()
    {
        // Arrange
        var existing = User.Create("b@gmail.com", "hash", "Binh", "0987654321", Roles.UserId);
        VneidReturns(Citizen);
        _userRepoMock.Setup(r => r.GetByPhoneNumberAsync("0987654321", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        existing.VneidSubject.Should().Be("sub-1");
        _tokenIssuerMock.Verify(t => t.IssueAsync(existing, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenMatchedAccountIsDeactivated_ShouldThrowAndNotLink()
    {
        // Arrange
        var existing = User.Create("b@gmail.com", "hash", "Binh", "0987654321", Roles.UserId);
        existing.Deactivate();
        VneidReturns(Citizen);
        _userRepoMock.Setup(r => r.GetByPhoneNumberAsync("0987654321", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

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
        var existing = User.CreateFromVneid("b@gmail.com", "Binh", "0987654321", "other-sub", Roles.UserId, emailVerified: true);
        VneidReturns(Citizen);
        _userRepoMock.Setup(r => r.GetByPhoneNumberAsync("0987654321", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        var act = () => _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidAlreadyLinked);
    }

    [Fact]
    public async Task Handle_WithTicketAndEmail_ShouldMailACodeAndKeepTheTicket()
    {
        // Arrange
        PendingIs(new VneidPendingLogin(Citizen));

        // Act
        var result = await _handler.Handle(Ticket(" Binh@Gmail.com "), CancellationToken.None);

        // Assert
        result.EmailCodeSent.Should().BeTrue();
        result.EmailTicket.Should().Be("t-1");
        result.Login.Should().BeNull();
        _savedPending!.Email.Should().Be("binh@gmail.com");
        _savedPending.EmailCode.Should().MatchRegex("^[0-9]{6}$");
        _savedPending.CodeExpiresAt.Should().Be(_time.Now + VneidLoginHandler.EmailCodeLifetime);
        _emailMock.Verify(e => e.SendVerificationEmailAsync("binh@gmail.com", "Trần Thị Bình", _savedPending.EmailCode!, It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ResendWithinCooldown_ShouldThrowWithSecondsLeft()
    {
        // Arrange
        PendingIs(CodeSentTo("binh@gmail.com"));
        _time.Now = _time.Now.AddSeconds(20);

        // Act
        var act = () => _handler.Handle(Ticket("binh@gmail.com"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*40 giây*");
        _emailMock.Verify(e => e.SendVerificationEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ChangingEmail_ShouldSendANewCodeRightAway()
    {
        // Arrange
        PendingIs(CodeSentTo("old@gmail.com"));

        // Act
        await _handler.Handle(Ticket("new@gmail.com"), CancellationToken.None);

        // Assert
        _savedPending!.Email.Should().Be("new@gmail.com");
        _emailMock.Verify(e => e.SendVerificationEmailAsync("new@gmail.com", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithRightCode_ShouldCreateUserWithVerifiedEmail()
    {
        // Arrange
        PendingIs(CodeSentTo("binh@gmail.com"));

        // Act
        var result = await _handler.Handle(Ticket("binh@gmail.com", "123456"), CancellationToken.None);

        // Assert
        result.Login.Should().Be(_issued);
        _storeMock.Verify(s => s.RemoveAsync("t-1", It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.AddAsync(It.Is<User>(u =>
            u.Email == "binh@gmail.com" && u.IsEmailVerified && u.VneidSubject == "sub-1" && u.PhoneNumber == "0987654321"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithRightCodeForExistingEmail_ShouldLinkThatAccount()
    {
        // Arrange
        var existing = User.Create("binh@gmail.com", "hash", "Binh", null, Roles.UserId);
        PendingIs(CodeSentTo("binh@gmail.com"));
        _userRepoMock.Setup(r => r.GetByEmailAsync("binh@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        await _handler.Handle(Ticket("binh@gmail.com", "123456"), CancellationToken.None);

        // Assert
        existing.VneidSubject.Should().Be("sub-1");
        existing.IsEmailVerified.Should().BeTrue();
        existing.PhoneNumber.Should().Be("0987654321");
        _tokenIssuerMock.Verify(t => t.IssueAsync(existing, null, null, It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenCitizenFinishedInAnotherTab_ShouldSignIntoThatAccount()
    {
        // Arrange
        var user = User.CreateFromVneid("binh@gmail.com", "Binh", null, "sub-1", Roles.UserId, emailVerified: true);
        PendingIs(CodeSentTo("binh@gmail.com"));
        _userRepoMock.Setup(r => r.GetByVneidSubjectAsync("sub-1", It.IsAny<CancellationToken>())).ReturnsAsync(user);

        // Act
        await _handler.Handle(Ticket("binh@gmail.com", "123456"), CancellationToken.None);

        // Assert
        _tokenIssuerMock.Verify(t => t.IssueAsync(user, null, null, It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("654321", "binh@gmail.com", 0)]
    [InlineData("123456", "other@gmail.com", 0)]
    [InlineData("123456", "binh@gmail.com", 11)]
    public async Task Handle_WithWrongOrExpiredCode_ShouldCountTheAttempt(string code, string email, int minutesLater)
    {
        // Arrange
        PendingIs(CodeSentTo("binh@gmail.com", failed: 1));
        _time.Now = _time.Now.AddMinutes(minutesLater);

        // Act
        var act = () => _handler.Handle(Ticket(email, code), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidEmailCodeInvalid);
        _savedPending!.FailedAttempts.Should().Be(2);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithFifthWrongCode_ShouldDropTheTicket()
    {
        // Arrange
        PendingIs(CodeSentTo("binh@gmail.com", failed: VneidLoginHandler.MaxEmailCodeAttempts - 1));

        // Act
        var act = () => _handler.Handle(Ticket("binh@gmail.com", "000000"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidEmailCodeTooManyAttempts);
        _storeMock.Verify(s => s.RemoveAsync("t-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithExpiredTicket_ShouldThrow()
    {
        // Arrange
        _storeMock.Setup(s => s.GetAsync("t-1", It.IsAny<CancellationToken>())).ReturnsAsync((VneidPendingLogin?)null);

        // Act
        var act = () => _handler.Handle(Ticket("a@gmail.com", "123456"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidTicketExpired);
    }

    [Theory]
    [InlineData(null, "v", "http://app/cb", "n", null, null, null, false)]
    [InlineData("c", "v", "http://app/cb", "n", null, null, null, true)]
    [InlineData(null, null, null, null, "t", "a@gmail.com", null, true)]
    [InlineData(null, null, null, null, "t", "a@gmail.com", "123456", true)]
    [InlineData(null, null, null, null, "t", "a@gmail.com", "12ab56", false)]
    [InlineData(null, null, null, null, "t", "not-an-email", null, false)]
    [InlineData(null, null, null, null, "t", null, null, false)]
    public void Validator_ShouldRequireCodeFieldsOrTicketWithEmail(
        string? code, string? verifier, string? redirect, string? nonce, string? ticket, string? email, string? emailCode, bool valid)
    {
        // Act
        var result = new VneidLoginCommandValidator().Validate(
            new VneidLoginCommand(code, verifier, redirect, nonce, ticket, email, emailCode));

        // Assert
        result.IsValid.Should().Be(valid);
    }
}
