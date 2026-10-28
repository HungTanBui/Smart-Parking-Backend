using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Identity.Infrastructure.Authentication;
using StackExchange.Redis;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class VerificationCodeServiceTests
{
    private readonly Mock<IConnectionMultiplexer> _redisMock = new();
    private readonly VerificationCodeService _service;

    public VerificationCodeServiceTests()
    {
        // Simulate Redis offline to test the concurrent in-memory fallback reliably
        _redisMock.Setup(r => r.IsConnected).Returns(false);
        _service = new VerificationCodeService(_redisMock.Object, NullLogger<VerificationCodeService>.Instance);
    }

    [Fact]
    public async Task ValidateAndConsumeCodeAsync_WithCorrectCode_ShouldReturnTrueAndConsumeCode()
    {
        var email = $"user_{Guid.NewGuid()}@example.com";
        var code = "123456";

        await _service.SaveVerificationCodeAsync(email, code, TimeSpan.FromMinutes(10));

        var isValid = await _service.ValidateAndConsumeCodeAsync(email, code);
        isValid.Should().BeTrue();

        // Second attempt should fail as code was consumed
        var isSecondValid = await _service.ValidateAndConsumeCodeAsync(email, code);
        isSecondValid.Should().BeFalse();
    }

    [Fact]
    public async Task ValidateCodeAsync_WithIncorrectCode_ShouldReturnFalse()
    {
        var email = $"user_{Guid.NewGuid()}@example.com";
        var code = "654321";

        await _service.SaveVerificationCodeAsync(email, code, TimeSpan.FromMinutes(10));

        var isValid = await _service.ValidateCodeAsync(email, "000000");
        isValid.Should().BeFalse();
    }

    [Fact]
    public async Task ValidateCodeAsync_WhenFailingFiveTimes_ShouldThrowAndInvalidateCode()
    {
        var email = $"brute_{Guid.NewGuid()}@example.com";
        var code = "888888";

        await _service.SaveVerificationCodeAsync(email, code, TimeSpan.FromMinutes(10));

        // 4 failed attempts should return false
        for (var i = 0; i < 4; i++)
        {
            var result = await _service.ValidateCodeAsync(email, "000000");
            result.Should().BeFalse();
        }

        // 5th attempt must throw InvalidOperationException
        Func<Task> act = async () => await _service.ValidateCodeAsync(email, "000000");
        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage("*Mã xác thực đã bị vô hiệu hóa do nhập sai quá nhiều lần*");

        // Subsequent attempt with correct code should still fail because code was invalidated
        Func<Task> subsequentAct = async () => await _service.ValidateCodeAsync(email, code);
        await subsequentAct.Should().ThrowAsync<InvalidOperationException>()
                           .WithMessage("*Mã xác thực đã bị vô hiệu hóa do nhập sai quá nhiều lần*");
    }

    [Fact]
    public async Task SaveVerificationCodeAsync_ShouldResetPreviousFailedAttempts()
    {
        var email = $"reset_attempts_{Guid.NewGuid()}@example.com";

        await _service.SaveVerificationCodeAsync(email, "111111", TimeSpan.FromMinutes(10));

        // Fail 2 times
        await _service.ValidateCodeAsync(email, "999999");
        await _service.ValidateCodeAsync(email, "999999");

        // User requests new code
        await _service.SaveVerificationCodeAsync(email, "222222", TimeSpan.FromMinutes(10));

        // Validating the new code should succeed
        var isValid = await _service.ValidateCodeAsync(email, "222222");
        isValid.Should().BeTrue();
    }
}
