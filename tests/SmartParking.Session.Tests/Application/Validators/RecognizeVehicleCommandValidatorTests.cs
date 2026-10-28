using FluentValidation.TestHelper;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using Xunit;

namespace SmartParking.Session.Tests.Application.Validators;

/// <summary>
/// Unit tests for <see cref="RecognizeVehicleCommandValidator"/>.
/// </summary>
public class RecognizeVehicleCommandValidatorTests
{
    private readonly RecognizeVehicleCommandValidator _validator = new();

    [Theory]
    [InlineData("checkin")]
    [InlineData("checkout")]
    [InlineData("CHECKIN")]
    [InlineData("CHECKOUT")]
    public void Validate_ValidCommand_ShouldNotHaveAnyErrors(string mode)
    {
        var command = new RecognizeVehicleCommand(
            ImageBytes: new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 },
            ContentType: "image/jpeg",
            Mode: mode);

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_NullOrEmptyImageBytes_ShouldHaveError()
    {
        var nullBytesCommand = new RecognizeVehicleCommand(
            ImageBytes: null!,
            ContentType: "image/jpeg",
            Mode: "checkin");

        var emptyBytesCommand = new RecognizeVehicleCommand(
            ImageBytes: Array.Empty<byte>(),
            ContentType: "image/png",
            Mode: "checkout");

        _validator.TestValidate(nullBytesCommand).ShouldHaveValidationErrorFor(x => x.ImageBytes);
        _validator.TestValidate(emptyBytesCommand).ShouldHaveValidationErrorFor(x => x.ImageBytes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("application/json")]
    [InlineData("application/pdf")]
    [InlineData("text/plain")]
    public void Validate_InvalidContentType_ShouldHaveError(string? contentType)
    {
        var command = new RecognizeVehicleCommand(
            ImageBytes: new byte[] { 1, 2, 3 },
            ContentType: contentType!,
            Mode: "checkin");

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.ContentType);
    }

    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("image/png")]
    [InlineData("image/webp")]
    [InlineData("IMAGE/JPEG")]
    public void Validate_ValidContentType_ShouldNotHaveContentTypeError(string contentType)
    {
        var command = new RecognizeVehicleCommand(
            ImageBytes: new byte[] { 1, 2, 3 },
            ContentType: contentType,
            Mode: "checkin");

        _validator.TestValidate(command).ShouldNotHaveValidationErrorFor(x => x.ContentType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("inspect")]
    [InlineData("entry")]
    [InlineData("exit")]
    public void Validate_InvalidMode_ShouldHaveError(string? mode)
    {
        var command = new RecognizeVehicleCommand(
            ImageBytes: new byte[] { 1, 2, 3 },
            ContentType: "image/jpeg",
            Mode: mode!);

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Mode);
    }
}
