using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class VerifyResetCodeHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IVerificationCodeService> _codeMock = new();
    private readonly VerifyResetCodeHandler _handler;

    public VerifyResetCodeHandlerTests()
    {
        _handler = new VerifyResetCodeHandler(_userRepoMock.Object, _codeMock.Object);
    }

    [Fact]
    public async Task Handle_WhenCodeIsValid_ShouldReturnTrue()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("test@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _codeMock.Setup(c => c.ValidateCodeAsync($"reset:{user.Email}", "123456", It.IsAny<CancellationToken>()))
                 .ReturnsAsync(true);

        var result = await _handler.Handle(new VerifyResetCodeCommand("test@gmail.com", "123456"), CancellationToken.None);

        result.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldThrow()
    {
        _userRepoMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        Func<Task> act = async () => await _handler.Handle(new VerifyResetCodeCommand("test@gmail.com", "123456"), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>()
                 .WithMessage(AuthMessages.VerificationCodeInvalidOrExpired);
        ex.Which.ErrorCode.Should().Be(ErrorCodes.VerificationCodeInvalidOrExpired);
    }

    [Fact]
    public async Task Handle_WhenCodeInvalid_ShouldThrow()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId);
        _userRepoMock.Setup(r => r.GetByEmailAsync("test@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _codeMock.Setup(c => c.ValidateCodeAsync($"reset:{user.Email}", "wrong", It.IsAny<CancellationToken>()))
                 .ReturnsAsync(false);

        Func<Task> act = async () => await _handler.Handle(new VerifyResetCodeCommand("test@gmail.com", "wrong"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage(AuthMessages.VerificationCodeInvalidOrExpired);
    }
}
