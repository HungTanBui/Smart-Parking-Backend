using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Interfaces;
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
    private readonly Mock<IUserSessionService> _sessionMock = new();
    private readonly Mock<IVehicleSyncGateway> _vehicleSyncMock = new();
    private readonly ManualTime _time = new();
    private readonly VneidLoginHandler _handler;
    private readonly LoginResult _issued = new("acc", "ref", "Bearer", 3600, new UserDto(Guid.NewGuid(), "x@gmail.com", "X", Roles.User));
    private VneidPendingLogin? _savedPending;

    private static readonly VneidLoginCommand CodeCommand = new("code-1", "verifier", "http://app/cb", "nonce-1");
    private static readonly VneidUserInfo Citizen = new("sub-1", "Trần Thị Bình", "0987654321", null, "2000-08-21");
    private static readonly IReadOnlyList<VneidVehicle> Cars = [new("51K-123.45", "Car", "ev", "VinFast", "VF 8", "Trắng")];
    private static readonly VneidUserInfo CitizenWithCars = Citizen with { Vehicles = Cars };

    public VneidLoginHandlerTests()
    {
        _handler = new VneidLoginHandler(_clientMock.Object, _storeMock.Object, _userRepoMock.Object,
            _tokenIssuerMock.Object, _emailMock.Object, _sessionMock.Object, _time, _vehicleSyncMock.Object);
        _tokenIssuerMock.Setup(t => t.IssueAsync(It.IsAny<User>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync(_issued);
        _storeMock.Setup(s => s.TryStartCooldownAsync("t-1", VneidLoginHandler.EmailCodeResendCooldown, It.IsAny<CancellationToken>()))
                  .ReturnsAsync(true);
        CounterIs(VneidLoginHandler.SendsCounter, 1);
        CounterIs(VneidLoginHandler.AttemptsCounter, 1);
        _storeMock.Setup(s => s.ExtendAsync("t-1", It.IsAny<VneidPendingLogin>(), It.IsAny<CancellationToken>()))
                  .Callback<string, VneidPendingLogin, CancellationToken>((_, p, _) => _savedPending = p)
                  .Returns(Task.CompletedTask);
    }

    private void VneidReturns(VneidUserInfo info) =>
        _clientMock.Setup(c => c.ExchangeCodeAsync("code-1", "verifier", "http://app/cb", "nonce-1", It.IsAny<CancellationToken>()))
                   .ReturnsAsync(info);

    private void PendingIs(VneidPendingLogin pending) =>
        _storeMock.Setup(s => s.GetAsync("t-1", It.IsAny<CancellationToken>())).ReturnsAsync(pending);

    private VneidPendingLogin CodeSentTo(string email, string code = "123456") =>
        new(Citizen, email, code, _time.Now.AddMinutes(10), _time.Now);

    /// <summary>The value the store's atomic counter returns for this call.</summary>
    private void CounterIs(string counter, long value) =>
        _storeMock.Setup(s => s.IncrementAsync("t-1", counter, It.IsAny<CancellationToken>())).ReturnsAsync(value);

    private void CooldownRunning() =>
        _storeMock.Setup(s => s.TryStartCooldownAsync("t-1", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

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
    public async Task Handle_WhenLinkedCitizenHasVehicles_ShouldSyncThemToThatUserAndIssueToken()
    {
        // Arrange
        var user = User.CreateFromVneid("a@gmail.com", "An", "0912", "sub-1", Roles.UserId, emailVerified: true);
        VneidReturns(CitizenWithCars);
        _userRepoMock.Setup(r => r.GetByVneidSubjectAsync("sub-1", It.IsAny<CancellationToken>())).ReturnsAsync(user);

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.Login.Should().Be(_issued);
        _vehicleSyncMock.Verify(v => v.SyncVneidVehiclesAsync(user.UserId, Cars, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenLinkedCitizenHasNoVehicles_ShouldNotCallVehicleService()
    {
        // Arrange
        var user = User.CreateFromVneid("a@gmail.com", "An", "0912", "sub-1", Roles.UserId, emailVerified: true);
        VneidReturns(Citizen with { Vehicles = [] });
        _userRepoMock.Setup(r => r.GetByVneidSubjectAsync("sub-1", It.IsAny<CancellationToken>())).ReturnsAsync(user);

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.Login.Should().Be(_issued);
        _vehicleSyncMock.Verify(v => v.SyncVneidVehiclesAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<VneidVehicle>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenLinkedCitizenIsDeactivated_ShouldNotSyncVehicles()
    {
        // Arrange
        var user = User.CreateFromVneid("a@gmail.com", "An", "0912", "sub-1", Roles.UserId, emailVerified: true);
        user.Deactivate();
        VneidReturns(CitizenWithCars);
        _userRepoMock.Setup(r => r.GetByVneidSubjectAsync("sub-1", It.IsAny<CancellationToken>())).ReturnsAsync(user);

        // Act
        var act = () => _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>();
        _vehicleSyncMock.Verify(v => v.SyncVneidVehiclesAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<VneidVehicle>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_NewCitizenWithVehicles_ShouldSyncAfterEmailIsProven()
    {
        // Arrange: the vehicles travel inside the pending ticket
        PendingIs(CodeSentTo("binh@gmail.com") with { Info = CitizenWithCars });

        // Act
        var result = await _handler.Handle(Ticket("binh@gmail.com", "123456"), CancellationToken.None);

        // Assert
        result.Login.Should().Be(_issued);
        _vehicleSyncMock.Verify(v => v.SyncVneidVehiclesAsync(It.IsAny<Guid>(), Cars, It.IsAny<CancellationToken>()), Times.Once);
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
        result.TicketExpiresAt.Should().Be(_time.Now + VneidPendingLogin.Lifetime);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenVneidProvidesEmail_ShouldStillAskToProveAnEmail()
    {
        // Arrange (an IdP email claim is not trusted to pick or create an account)
        VneidReturns(Citizen with { Email = "Binh@Gmail.com" });
        _storeMock.Setup(s => s.CreateAsync(It.IsAny<VneidUserInfo>(), It.IsAny<CancellationToken>())).ReturnsAsync("t-1");

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.RequiresEmail.Should().BeTrue();
        _userRepoMock.Verify(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenAnAccountHasTheCitizensPhone_ShouldNotLinkIt()
    {
        // Arrange (profile phones are unverified, so anyone could have typed the citizen's number)
        var squatter = User.Create("attacker@gmail.com", "hash", "Attacker", "0987654321", Roles.UserId);
        VneidReturns(Citizen);
        _userRepoMock.Setup(r => r.GetByPhoneNumberAsync("0987654321", It.IsAny<CancellationToken>())).ReturnsAsync(squatter);
        _storeMock.Setup(s => s.CreateAsync(Citizen, It.IsAny<CancellationToken>())).ReturnsAsync("t-1");

        // Act
        var result = await _handler.Handle(CodeCommand, CancellationToken.None);

        // Assert
        result.RequiresEmail.Should().BeTrue();
        squatter.VneidSubject.Should().BeNull();
        _tokenIssuerMock.Verify(t => t.IssueAsync(It.IsAny<User>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenEmailAccountIsDeactivated_ShouldThrowAndNotLink()
    {
        // Arrange
        var existing = User.Create("binh@gmail.com", "hash", "Binh", null, Roles.UserId);
        existing.MarkEmailAsVerified();
        existing.Deactivate();
        PendingIs(CodeSentTo("binh@gmail.com"));
        _userRepoMock.Setup(r => r.GetByEmailAsync("binh@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        var act = () => _handler.Handle(Ticket("binh@gmail.com", "123456"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.AccountDeactivated);
        existing.VneidSubject.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenEmailAccountHasAnotherVneid_ShouldThrow()
    {
        // Arrange
        var existing = User.CreateFromVneid("binh@gmail.com", "Binh", null, "other-sub", Roles.UserId, emailVerified: true);
        PendingIs(CodeSentTo("binh@gmail.com"));
        _userRepoMock.Setup(r => r.GetByEmailAsync("binh@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        var act = () => _handler.Handle(Ticket("binh@gmail.com", "123456"), CancellationToken.None);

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
        result.TicketExpiresAt.Should().Be(_time.Now + VneidPendingLogin.Lifetime);
        _storeMock.Verify(s => s.ExtendAsync("t-1", It.IsAny<VneidPendingLogin>(), It.IsAny<CancellationToken>()), Times.Once);
        _savedPending!.Email.Should().Be("binh@gmail.com");
        _storeMock.Verify(s => s.IncrementAsync("t-1", VneidLoginHandler.SendsCounter, It.IsAny<CancellationToken>()), Times.Once);
        _savedPending.EmailCode.Should().MatchRegex("^[0-9]{6}$");
        _savedPending.CodeExpiresAt.Should().Be(_time.Now + VneidLoginHandler.EmailCodeLifetime);
        _emailMock.Verify(e => e.SendVerificationEmailAsync("binh@gmail.com", "Trần Thị Bình", _savedPending.EmailCode!, It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that an email timeout with an active caller token is reported as a send failure.
    /// </summary>
    [Fact]
    public async Task Handle_WhenEmailSendTimesOut_ShouldReturnServiceUnavailable()
    {
        PendingIs(new VneidPendingLogin(Citizen));
        _emailMock.Setup(e => e.SendVerificationEmailAsync(
                "binh@gmail.com", Citizen.FullName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException("Email timeout"));
        using var cancellation = new CancellationTokenSource();

        var act = () => _handler.Handle(Ticket("binh@gmail.com"), cancellation.Token);

        await act.Should().ThrowAsync<ServiceUnavailableException>();
        cancellation.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_ResendWithinCooldown_ShouldThrowWithSecondsLeft()
    {
        // Arrange
        PendingIs(CodeSentTo("binh@gmail.com"));
        CooldownRunning();
        _time.Now = _time.Now.AddSeconds(20);

        // Act
        var act = () => _handler.Handle(Ticket("binh@gmail.com"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*40 giây*");
        _emailMock.Verify(e => e.SendVerificationEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ChangingEmailWithinCooldown_ShouldStillWait()
    {
        // Arrange (the wait belongs to the ticket, otherwise switching emails floods mail and resets guesses)
        PendingIs(CodeSentTo("old@gmail.com"));
        CooldownRunning();
        _time.Now = _time.Now.AddSeconds(5);

        // Act
        var act = () => _handler.Handle(Ticket("new@gmail.com"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*55 giây*");
        _emailMock.Verify(e => e.SendVerificationEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ResendAfterCooldown_ShouldNotTouchTheWrongGuessCount()
    {
        // Arrange
        PendingIs(CodeSentTo("old@gmail.com"));
        _time.Now = _time.Now.AddSeconds(61);

        // Act
        await _handler.Handle(Ticket("new@gmail.com"), CancellationToken.None);

        // Assert
        _savedPending!.Email.Should().Be("new@gmail.com");
        _storeMock.Verify(s => s.IncrementAsync("t-1", VneidLoginHandler.AttemptsCounter, It.IsAny<CancellationToken>()), Times.Never);
        _storeMock.Verify(s => s.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_SendingMoreThanMaxCodes_ShouldDropTheTicket()
    {
        // Arrange
        PendingIs(CodeSentTo("binh@gmail.com"));
        CounterIs(VneidLoginHandler.SendsCounter, VneidLoginHandler.MaxEmailCodeSends + 1);
        _time.Now = _time.Now.AddMinutes(2);

        // Act
        var act = () => _handler.Handle(Ticket("binh@gmail.com"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidEmailCodeTooManySends);
        _storeMock.Verify(s => s.RemoveAsync("t-1", It.IsAny<CancellationToken>()), Times.Once);
        _emailMock.Verify(e => e.SendVerificationEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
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
    public async Task Handle_WithRightCodeForVerifiedEmailAccount_ShouldLinkAndKeepItsPassword()
    {
        // Arrange
        var existing = User.Create("binh@gmail.com", "hash", "Binh", null, Roles.UserId);
        existing.MarkEmailAsVerified();
        PendingIs(CodeSentTo("binh@gmail.com"));
        _userRepoMock.Setup(r => r.GetByEmailAsync("binh@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        // Act
        await _handler.Handle(Ticket("binh@gmail.com", "123456"), CancellationToken.None);

        // Assert
        existing.VneidSubject.Should().Be("sub-1");
        existing.HasPassword.Should().BeTrue();
        existing.PhoneNumber.Should().Be("0987654321");
        _sessionMock.Verify(s => s.RevokeSessionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _tokenIssuerMock.Verify(t => t.IssueAsync(existing, null, null, It.IsAny<CancellationToken>()), Times.Once);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithRightCodeForUnverifiedEmailAccount_ShouldDropTheOldPasswordAndSessions()
    {
        // Arrange (someone registered the citizen's email first and never proved it)
        var squatter = User.Create("binh@gmail.com", "attacker-hash", "Binh", null, Roles.UserId);
        PendingIs(CodeSentTo("binh@gmail.com"));
        _userRepoMock.Setup(r => r.GetByEmailAsync("binh@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync(squatter);

        // Act
        await _handler.Handle(Ticket("binh@gmail.com", "123456"), CancellationToken.None);

        // Assert
        squatter.HasPassword.Should().BeFalse();
        squatter.IsEmailVerified.Should().BeTrue();
        squatter.VneidSubject.Should().Be("sub-1");
        _sessionMock.Verify(s => s.RevokeSessionAsync(squatter.UserId, It.IsAny<CancellationToken>()), Times.Once);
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
        PendingIs(CodeSentTo("binh@gmail.com"));
        CounterIs(VneidLoginHandler.AttemptsCounter, 2);
        _time.Now = _time.Now.AddMinutes(minutesLater);

        // Act
        var act = () => _handler.Handle(Ticket(email, code), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidEmailCodeInvalid);
        _storeMock.Verify(s => s.IncrementAsync("t-1", VneidLoginHandler.AttemptsCounter, It.IsAny<CancellationToken>()), Times.Once);
        _storeMock.Verify(s => s.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithFifthWrongCode_ShouldDropTheTicket()
    {
        // Arrange
        PendingIs(CodeSentTo("binh@gmail.com"));
        CounterIs(VneidLoginHandler.AttemptsCounter, VneidLoginHandler.MaxEmailCodeAttempts);

        // Act
        var act = () => _handler.Handle(Ticket("binh@gmail.com", "000000"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidEmailCodeTooManyAttempts);
        _storeMock.Verify(s => s.RemoveAsync("t-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_AttemptBeyondTheLimit_ShouldBeRejectedEvenWithTheRightCode()
    {
        // Arrange (a parallel guess that arrives after the limit was used up)
        PendingIs(CodeSentTo("binh@gmail.com"));
        CounterIs(VneidLoginHandler.AttemptsCounter, VneidLoginHandler.MaxEmailCodeAttempts + 1);

        // Act
        var act = () => _handler.Handle(Ticket("binh@gmail.com", "123456"), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidEmailCodeTooManyAttempts);
        _tokenIssuerMock.Verify(t => t.IssueAsync(It.IsAny<User>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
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
