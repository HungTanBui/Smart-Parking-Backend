using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.ResendCode;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class ResendCodeHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IEmailService> _emailMock = new();
    private readonly Mock<IVerificationCodeService> _codeMock = new();
    private readonly ResendCodeHandler _handler;

    public ResendCodeHandlerTests()
    {
        _handler = new ResendCodeHandler(_userRepoMock.Object, _emailMock.Object, _codeMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValidUnverifiedUser_ShouldSaveNewCodeAndReturnTrue()
    {
        var user = User.Create("resend@gmail.com", "pass", "Resend User", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("resend@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var result = await _handler.Handle(new ResendCodeCommand("resend@gmail.com"), CancellationToken.None);

        result.Should().BeTrue();
        _codeMock.Verify(c => c.SaveVerificationCodeAsync(
            user.Email,
            It.Is<string>(s => s.Length == 6),
            TimeSpan.FromMinutes(15),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldLookLikeSuccessWithoutSendingCode()
    {
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var result = await _handler.Handle(new ResendCodeCommand("notfound@gmail.com"), CancellationToken.None);

        result.Should().BeTrue();
        _codeMock.Verify(c => c.SaveVerificationCodeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenUserAlreadyVerified_ShouldThrowEmailAlreadyVerified()
    {
        var user = User.Create("verified@gmail.com", "pass", "Verified User", null, Roles.UserId);
        user.MarkEmailAsVerified();

        _userRepoMock.Setup(r => r.GetByEmailAsync("verified@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        Func<Task> act = async () => await _handler.Handle(new ResendCodeCommand("verified@gmail.com"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.EmailAlreadyVerified);
    }
}
