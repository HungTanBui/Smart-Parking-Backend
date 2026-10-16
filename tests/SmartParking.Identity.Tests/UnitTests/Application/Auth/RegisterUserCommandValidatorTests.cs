using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Register;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class RegisterUserCommandValidatorTests
{
    private readonly RegisterUserCommandValidator _validator = new();

    [Theory]
    [InlineData("valid.user@gmail.com", "Nguyen Van A", "Pass1234!", "Pass1234!", true)]
    [InlineData("valid.user@outlook.com", "Nguyen Van A", "Pass1234!", "Pass1234!", true)]
    [InlineData("valid.user@hotmail.com", "Nguyen Van A", "Pass1234!", "Pass1234!", true)]
    [InlineData("invalid.domain@yahoo.com", "Nguyen Van A", "Pass1234!", "Pass1234!", false)]
    [InlineData("", "Nguyen Van A", "Pass1234!", "Pass1234!", false)]
    [InlineData("valid.user@gmail.com", "Short", "Pass1234!", "Pass1234!", false)]
    [InlineData("valid.user@gmail.com", "Nguyen Van A", "short", "short", false)] // no uppercase, no special, < 8 chars
    [InlineData("valid.user@gmail.com", "Nguyen Van A", "Pass1234!", "Mismatch!", false)]
    public void Validate_Cases_ShouldMatchExpectedValidity(string email, string fullName, string password, string confirmPassword, bool expectedValid)
    {
        var command = new RegisterUserCommand(email, fullName, password, confirmPassword);
        var result = _validator.Validate(command);
        result.IsValid.Should().Be(expectedValid);
    }
}
