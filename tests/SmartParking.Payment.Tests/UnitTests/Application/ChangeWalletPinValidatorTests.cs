using FluentAssertions;
using SmartParking.Payment.Application.Features.Wallet.Commands.ChangeWalletPin;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class ChangeWalletPinValidatorTests
{
    /// <summary>Checks PIN format, confirmation and difference rules independently.</summary>
    /// <param name="oldPin">The existing PIN.</param>
    /// <param name="newPin">The new PIN.</param>
    /// <param name="confirmation">The confirmation.</param>
    /// <param name="field">The expected invalid field, or null.</param>
    [Theory]
    [InlineData("123456", "654321", "654321", null)]
    [InlineData("", "654321", "654321", "OldPin")]
    [InlineData("12345", "654321", "654321", "OldPin")]
    [InlineData("abcdef", "654321", "654321", "OldPin")]
    [InlineData("123456", "", "", "NewPin")]
    [InlineData("123456", "abcdef", "abcdef", "NewPin")]
    [InlineData("123456", "123456", "123456", "NewPin")]
    [InlineData("123456", "654321", "", "ConfirmNewPin")]
    [InlineData("123456", "654321", "111111", "ConfirmNewPin")]
    public void Validate_PinInputs_ReportsRelevantField(string oldPin, string newPin, string confirmation, string? field)
    {
        var result = new ChangeWalletPinCommandValidator().Validate(new ChangeWalletPinCommand(Guid.NewGuid(), oldPin, newPin, confirmation));
        if (field == null) result.IsValid.Should().BeTrue();
        else { result.IsValid.Should().BeFalse(); result.Errors.Should().Contain(e => e.PropertyName == field && !string.IsNullOrWhiteSpace(e.ErrorMessage)); }
    }

    /// <summary>Checks an empty owner cannot change a wallet PIN.</summary>
    [Fact]
    public void Validate_EmptyOwner_ReturnsUserIdError()
    {
        new ChangeWalletPinCommandValidator().Validate(new ChangeWalletPinCommand(Guid.Empty, "123456", "654321", "654321")).Errors.Should().Contain(e => e.PropertyName == "UserId");
    }
}
