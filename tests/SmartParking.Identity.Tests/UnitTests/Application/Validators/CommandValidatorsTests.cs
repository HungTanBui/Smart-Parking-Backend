using FluentAssertions;
using FluentValidation.TestHelper;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword;
using SmartParking.Identity.Application.Features.Auth.Commands.GoogleLogin;
using SmartParking.Identity.Application.Features.Auth.Commands.RefreshToken;
using SmartParking.Identity.Application.Features.Auth.Commands.ResendCode;
using SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword;
using SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;
using SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode;
using SmartParking.Identity.Application.Features.Users.Commands.ChangePassword;
using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using Xunit;

namespace SmartParking.Identity.Tests.UnitTests.Application.Validators;

/// <summary>
/// Functional unit tests for identity command validators.
/// </summary>
public class CommandValidatorsTests
{
    [Fact]
    public void VerifyEmailCommandValidator_ShouldValidateCorrectly()
    {
        var validator = new VerifyEmailCommandValidator();

        // Valid
        var valid = new VerifyEmailCommand("user@gmail.com", "123456");
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        // Invalid Email
        validator.TestValidate(new VerifyEmailCommand("", "123456"))
            .ShouldHaveValidationErrorFor(x => x.Email);
        validator.TestValidate(new VerifyEmailCommand("invalid-email", "123456"))
            .ShouldHaveValidationErrorFor(x => x.Email);

        // Invalid Code
        validator.TestValidate(new VerifyEmailCommand("user@gmail.com", ""))
            .ShouldHaveValidationErrorFor(x => x.Code);
        validator.TestValidate(new VerifyEmailCommand("user@gmail.com", "123"))
            .ShouldHaveValidationErrorFor(x => x.Code);
        validator.TestValidate(new VerifyEmailCommand("user@gmail.com", "12345a"))
            .ShouldHaveValidationErrorFor(x => x.Code);
    }

    [Fact]
    public void ResendCodeCommandValidator_ShouldValidateCorrectly()
    {
        var validator = new ResendCodeCommandValidator();

        validator.TestValidate(new ResendCodeCommand("user@gmail.com"))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new ResendCodeCommand(""))
            .ShouldHaveValidationErrorFor(x => x.Email);

        validator.TestValidate(new ResendCodeCommand("not-an-email"))
            .ShouldHaveValidationErrorFor(x => x.Email);
    }

    [Fact]
    public void GoogleLoginCommandValidator_ShouldValidateCorrectly()
    {
        var validator = new GoogleLoginCommandValidator();

        validator.TestValidate(new GoogleLoginCommand("valid-token"))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new GoogleLoginCommand(""))
            .ShouldHaveValidationErrorFor(x => x.IdToken);
    }

    [Fact]
    public void ChangePasswordCommandValidator_ShouldValidateCorrectly()
    {
        var validator = new ChangePasswordCommandValidator();

        // Valid
        var valid = new ChangePasswordCommand(Guid.NewGuid(), "OldP@ss123", "NewP@ss456");
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        // Empty UserId
        validator.TestValidate(new ChangePasswordCommand(Guid.Empty, "OldP@ss123", "NewP@ss456"))
            .ShouldHaveValidationErrorFor(x => x.UserId);

        // Empty OldPassword
        validator.TestValidate(new ChangePasswordCommand(Guid.NewGuid(), "", "NewP@ss456"))
            .ShouldHaveValidationErrorFor(x => x.OldPassword);

        // Invalid NewPassword
        validator.TestValidate(new ChangePasswordCommand(Guid.NewGuid(), "OldP@ss123", ""))
            .ShouldHaveValidationErrorFor(x => x.NewPassword);
        validator.TestValidate(new ChangePasswordCommand(Guid.NewGuid(), "OldP@ss123", "short"))
            .ShouldHaveValidationErrorFor(x => x.NewPassword);
        validator.TestValidate(new ChangePasswordCommand(Guid.NewGuid(), "OldP@ss123", "lowercaseonly123!"))
            .ShouldHaveValidationErrorFor(x => x.NewPassword);
        validator.TestValidate(new ChangePasswordCommand(Guid.NewGuid(), "OldP@ss123", "NoSpecialChar123"))
            .ShouldHaveValidationErrorFor(x => x.NewPassword);
        validator.TestValidate(new ChangePasswordCommand(Guid.NewGuid(), "OldP@ss123", "NoDigitChar!@#"))
            .ShouldHaveValidationErrorFor(x => x.NewPassword);

        // Same password
        validator.TestValidate(new ChangePasswordCommand(Guid.NewGuid(), "SameP@ss123", "SameP@ss123"))
            .ShouldHaveValidationErrorFor(x => x.NewPassword);
    }

    [Fact]
    public void UpdateProfileCommandValidator_ShouldValidateCorrectly()
    {
        var validator = new UpdateProfileCommandValidator();

        // Valid with supported email domain
        var valid = new UpdateProfileCommand(Guid.NewGuid(), "John Doe", "0987654321", null, Email: "john.doe@gmail.com");
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        // Email is never changed by this command (the handler rejects a different one), so an existing
        // seed address such as @spacein.local must not block editing the other fields.
        validator.TestValidate(new UpdateProfileCommand(Guid.NewGuid(), "John Doe", "0987654321", null, Email: "demo.staff1@spacein.local"))
            .ShouldNotHaveValidationErrorFor(x => x.Email);

        // Empty UserId
        validator.TestValidate(new UpdateProfileCommand(Guid.Empty, "John Doe", "0987654321", null))
            .ShouldHaveValidationErrorFor(x => x.UserId);

        // Short FullName
        validator.TestValidate(new UpdateProfileCommand(Guid.NewGuid(), "J", "0987654321", null))
            .ShouldHaveValidationErrorFor(x => x.FullName);

        // Long FullName
        validator.TestValidate(new UpdateProfileCommand(Guid.NewGuid(), new string('A', 201), "0987654321", null))
            .ShouldHaveValidationErrorFor(x => x.FullName);

        // Invalid Phone
        validator.TestValidate(new UpdateProfileCommand(Guid.NewGuid(), "John Doe", "123", null))
            .ShouldHaveValidationErrorFor(x => x.PhoneNumber);

        // Avatar too large
        var largeBytes = new byte[6 * 1024 * 1024];
        validator.TestValidate(new UpdateProfileCommand(Guid.NewGuid(), "John Doe", "0987654321", largeBytes))
            .ShouldHaveValidationErrorFor(x => x.AvatarData!.Length);
    }

    [Fact]
    public void ForgotPasswordCommandValidator_ShouldValidateCorrectly()
    {
        var validator = new ForgotPasswordCommandValidator();

        // Valid
        validator.TestValidate(new ForgotPasswordCommand("test@gmail.com")).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new ForgotPasswordCommand("test@outlook.com")).ShouldNotHaveAnyValidationErrors();

        // Invalid
        validator.TestValidate(new ForgotPasswordCommand(""))
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(AuthMessages.EmailRequired);

        validator.TestValidate(new ForgotPasswordCommand("not-an-email"))
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(AuthMessages.EmailInvalidFormat);

        validator.TestValidate(new ForgotPasswordCommand("user@yahoo.com"))
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(AuthMessages.EmailDomainNotSupported);
    }

    [Fact]
    public void RefreshTokenCommandValidator_ShouldValidateCorrectly()
    {
        var validator = new RefreshTokenCommandValidator();

        validator.TestValidate(new RefreshTokenCommand("valid-refresh-token")).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new RefreshTokenCommand("")).ShouldHaveValidationErrorFor(x => x.RefreshToken);
    }

    [Fact]
    public void VerifyResetCodeCommandValidator_ShouldValidateCorrectly()
    {
        var validator = new VerifyResetCodeCommandValidator();

        validator.TestValidate(new VerifyResetCodeCommand("test@gmail.com", "123456")).ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new VerifyResetCodeCommand("", "123456"))
            .ShouldHaveValidationErrorFor(x => x.Email);

        validator.TestValidate(new VerifyResetCodeCommand("test@gmail.com", "12345"))
            .ShouldHaveValidationErrorFor(x => x.Code);

        validator.TestValidate(new VerifyResetCodeCommand("test@gmail.com", "12345a"))
            .ShouldHaveValidationErrorFor(x => x.Code);
    }

    [Fact]
    public void ResetPasswordCommandValidator_ShouldValidateCorrectly()
    {
        var validator = new ResetPasswordCommandValidator();

        // Valid
        validator.TestValidate(new ResetPasswordCommand("test@gmail.com", "123456", "SecurePass123!", "SecurePass123!"))
            .ShouldNotHaveAnyValidationErrors();

        // Passwords do not match
        validator.TestValidate(new ResetPasswordCommand("test@gmail.com", "123456", "SecurePass123!", "MismatchPass123!"))
            .ShouldHaveValidationErrorFor(x => x.ConfirmPassword)
            .WithErrorMessage(AuthMessages.ConfirmPasswordMismatch);

        // Password too short
        validator.TestValidate(new ResetPasswordCommand("test@gmail.com", "123456", "Short1!", "Short1!"))
            .ShouldHaveValidationErrorFor(x => x.NewPassword)
            .WithErrorMessage(AuthMessages.PasswordMinLength);
    }
}
