using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class WalletOtpServiceTests
{
    private readonly WalletOtpService _service;

    public WalletOtpServiceTests()
    {
        _service = new WalletOtpService(NullLogger<WalletOtpService>.Instance, null);
    }

    [Fact]
    public async Task SaveOtp_And_ValidateAndConsumeOtp_WithCorrectOtp_ShouldReturnTrue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var otp = "123456";

        // Act
        await _service.SaveOtpAsync(userId, otp, TimeSpan.FromMinutes(10));
        var isValid = await _service.ValidateAndConsumeOtpAsync(userId, otp);

        // Assert
        isValid.Should().BeTrue();

        // Once consumed, subsequent validation should return false
        var secondAttempt = await _service.ValidateAndConsumeOtpAsync(userId, otp);
        secondAttempt.Should().BeFalse();
    }

    [Fact]
    public async Task ValidateAndConsumeOtp_WithIncorrectOtp_ShouldReturnFalseAndDecrementAttempts()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var correctOtp = "123456";
        var wrongOtp = "654321";

        // Act
        await _service.SaveOtpAsync(userId, correctOtp, TimeSpan.FromMinutes(10));
        var isValid = await _service.ValidateAndConsumeOtpAsync(userId, wrongOtp);
        var remaining = await _service.GetRemainingAttemptsAsync(userId);

        // Assert
        isValid.Should().BeFalse();
        remaining.Should().Be(4);
    }

    [Fact]
    public async Task ValidateAndConsumeOtp_After5FailedAttempts_ShouldLockAndReturnZeroRemaining()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var correctOtp = "123456";

        await _service.SaveOtpAsync(userId, correctOtp, TimeSpan.FromMinutes(10));

        // Act - fail 5 times
        for (int i = 0; i < 5; i++)
        {
            await _service.ValidateAndConsumeOtpAsync(userId, "000000");
        }

        var remaining = await _service.GetRemainingAttemptsAsync(userId);
        var attemptWithCorrectOtp = await _service.ValidateAndConsumeOtpAsync(userId, correctOtp);

        // Assert
        remaining.Should().Be(0);
        attemptWithCorrectOtp.Should().BeFalse();
    }
}

