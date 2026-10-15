using SmartParking.Identity.Application.Features.Auth.Commands.Login;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class LoginCommandValidatorTests
{
    private readonly LoginCommandValidator _validator = new();

    [Theory]
    [InlineData("valid@gmail.com", "Password123!", true)]
    [InlineData("", "Password123!", false)]
    [InlineData("not-an-email", "Password123!", false)]
    [InlineData("valid@gmail.com", "", false)]
    public void Validate_LoginCommand_ShouldMatchExpectedValidity(string email, string password, bool expectedValid)
    {
        var command = new LoginCommand(email, password, null, null);
        var result = _validator.Validate(command);
        result.IsValid.Should().Be(expectedValid);
    }
}
