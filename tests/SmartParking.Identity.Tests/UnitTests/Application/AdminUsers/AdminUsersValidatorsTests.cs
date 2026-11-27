using FluentValidation.TestHelper;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;

namespace SmartParking.Identity.Tests.UnitTests.Application.AdminUsers;

/// <summary>
/// Unit tests for Admin Users command validators, including email domain synchronization with login.
/// </summary>
public class AdminUsersValidatorsTests
{
    private readonly CreateUserCommandValidator _createValidator = new();
    private readonly UpdateUserRoleCommandValidator _updateRoleValidator = new();
    private readonly LoginCommandValidator _loginValidator = new();

    /// <summary>
    /// Tests that CreateUserCommandValidator passes for all supported Google and Microsoft email domains and synchronizes with LoginCommandValidator.
    /// </summary>
    [Theory]
    [InlineData("admin.user@gmail.com")]
    [InlineData("staff.user@googlemail.com")]
    [InlineData("manager.user@outlook.com")]
    [InlineData("staff.user@hotmail.com")]
    [InlineData("customer@live.com")]
    [InlineData("operator@msn.com")]
    [InlineData("USER.NAME+tag@GMAIL.COM")]
    public void CreateUserCommandValidator_SupportedEmailDomains_ShouldPassAndSyncWithLogin(string email)
    {
        var createCommand = new CreateUserCommand(
            FullName: "Valid Name",
            Email: email,
            PhoneNumber: "0901234567",
            Password: "Password@123",
            Role: "manager",
            IsActive: true);

        var loginCommand = new LoginCommand(email, "Password@123");

        _createValidator.TestValidate(createCommand).ShouldNotHaveAnyValidationErrors();
        _loginValidator.TestValidate(loginCommand).ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>
    /// Tests that CreateUserCommandValidator rejects unsupported email domains in synchronization with LoginCommandValidator.
    /// </summary>
    [Theory]
    [InlineData("user@spacein.vn")]
    [InlineData("user@yahoo.com")]
    [InlineData("user@company.com")]
    [InlineData("user@icloud.com")]
    [InlineData("user@fpt.edu.vn")]
    public void CreateUserCommandValidator_UnsupportedEmailDomains_ShouldFailAndSyncWithLogin(string unsupportedEmail)
    {
        var createCommand = new CreateUserCommand(
            FullName: "Valid Name",
            Email: unsupportedEmail,
            PhoneNumber: "0901234567",
            Password: "Password@123",
            Role: "staff",
            IsActive: true);

        var loginCommand = new LoginCommand(unsupportedEmail, "Password@123");

        var createResult = _createValidator.TestValidate(createCommand);
        createResult.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(AuthMessages.EmailDomainNotSupported);

        var loginResult = _loginValidator.TestValidate(loginCommand);
        loginResult.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(AuthMessages.EmailDomainNotSupported);
    }

    /// <summary>
    /// Tests that CreateUserCommandValidator validates FullName requirements.
    /// </summary>
    [Fact]
    public void CreateUserCommandValidator_InvalidFullName_ShouldHaveErrors()
    {
        var emptyName = new CreateUserCommand(
            FullName: string.Empty,
            Email: "valid@gmail.com",
            PhoneNumber: null,
            Password: null,
            Role: "staff");

        var longName = new CreateUserCommand(
            FullName: new string('A', 201),
            Email: "valid@gmail.com",
            PhoneNumber: null,
            Password: null,
            Role: "staff");

        _createValidator.TestValidate(emptyName).ShouldHaveValidationErrorFor(x => x.FullName);
        _createValidator.TestValidate(longName).ShouldHaveValidationErrorFor(x => x.FullName);
    }

    /// <summary>
    /// Tests that CreateUserCommandValidator validates empty or malformed Email input.
    /// </summary>
    [Fact]
    public void CreateUserCommandValidator_InvalidEmail_ShouldHaveErrors()
    {
        var emptyEmail = new CreateUserCommand(
            FullName: "Valid Name",
            Email: string.Empty,
            PhoneNumber: null,
            Password: null,
            Role: "staff");

        var invalidEmail = new CreateUserCommand(
            FullName: "Valid Name",
            Email: "not-an-email",
            PhoneNumber: null,
            Password: null,
            Role: "staff");

        _createValidator.TestValidate(emptyEmail).ShouldHaveValidationErrorFor(x => x.Email);
        _createValidator.TestValidate(invalidEmail).ShouldHaveValidationErrorFor(x => x.Email);
    }

    /// <summary>
    /// Tests that CreateUserCommandValidator validates optional custom password complexity when provided.
    /// </summary>
    [Theory]
    [InlineData("short1!")]
    [InlineData("nouppercase123!")]
    [InlineData("NoDigitPassword!")]
    [InlineData("NoSpecialChar123")]
    public void CreateUserCommandValidator_WeakCustomPassword_ShouldHaveErrors(string weakPassword)
    {
        var command = new CreateUserCommand(
            FullName: "Valid Name",
            Email: "valid@gmail.com",
            PhoneNumber: null,
            Password: weakPassword,
            Role: "staff");

        _createValidator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Password);
    }

    /// <summary>
    /// Tests that CreateUserCommandValidator requires a password; there is no shared default password any more.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateUserCommandValidator_EmptyOrNullPassword_ShouldHavePasswordRequiredError(string? password)
    {
        var command = new CreateUserCommand(
            FullName: "Valid Name",
            Email: "valid@outlook.com",
            PhoneNumber: null,
            Password: password,
            Role: "staff");

        _createValidator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Password)
            .WithErrorMessage(AuthMessages.PasswordRequired);
    }

    /// <summary>
    /// Tests that login accepts the reserved seed domain used by demo accounts, while account creation still rejects it.
    /// </summary>
    [Theory]
    [InlineData("demo.manager@spacein.local")]
    [InlineData("DEMO.STAFF1@SPACEIN.LOCAL")]
    public void LoginCommandValidator_SeedDomain_ShouldPassButCreateUserShouldFail(string email)
    {
        _loginValidator.TestValidate(new LoginCommand(email, "Password@123")).ShouldNotHaveAnyValidationErrors();

        var createCommand = new CreateUserCommand("Valid Name", email, null, "Password@123", "staff");
        _createValidator.TestValidate(createCommand).ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(AuthMessages.EmailDomainNotSupported);
    }

    /// <summary>
    /// Tests that CreateUserCommandValidator validates Role against allowed system roles.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("superadmin")]
    [InlineData("guest")]
    public void CreateUserCommandValidator_InvalidRole_ShouldHaveErrors(string role)
    {
        var command = new CreateUserCommand(
            FullName: "Valid Name",
            Email: "valid@gmail.com",
            PhoneNumber: null,
            Password: null,
            Role: role);

        _createValidator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Role);
    }

    /// <summary>
    /// Tests that UpdateUserRoleCommandValidator passes for valid role update input.
    /// </summary>
    [Fact]
    public void UpdateUserRoleCommandValidator_ValidCommand_ShouldNotHaveErrors()
    {
        var command = new UpdateUserRoleCommand(
            UserId: Guid.NewGuid().ToString(),
            Role: "admin",
            Reason: "Promoted to run lot B");

        var result = _updateRoleValidator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>
    /// Tests that UpdateUserRoleCommandValidator validates UserId requirements.
    /// </summary>
    [Fact]
    public void UpdateUserRoleCommandValidator_EmptyUserId_ShouldHaveErrors()
    {
        var command = new UpdateUserRoleCommand(
            UserId: string.Empty,
            Role: "manager");

        _updateRoleValidator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.UserId);
    }

    /// <summary>
    /// Tests that UpdateUserRoleCommandValidator validates Role against allowed system roles.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("superadmin")]
    [InlineData("invalid_role")]
    public void UpdateUserRoleCommandValidator_InvalidRole_ShouldHaveErrors(string role)
    {
        var command = new UpdateUserRoleCommand(
            UserId: Guid.NewGuid().ToString(),
            Role: role);

        _updateRoleValidator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Role);
    }
}
