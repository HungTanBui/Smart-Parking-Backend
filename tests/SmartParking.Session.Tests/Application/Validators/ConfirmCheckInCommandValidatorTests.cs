using FluentValidation.TestHelper;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using Xunit;

namespace SmartParking.Session.Tests.Application.Validators;

/// <summary>
/// Unit tests for <see cref="ConfirmCheckInCommandValidator"/>.
/// </summary>
public class ConfirmCheckInCommandValidatorTests
{
    private readonly ConfirmCheckInCommandValidator _validator = new();

    [Fact]
    public void Validate_ValidCommand_ShouldNotHaveAnyErrors()
    {
        var command = new ConfirmCheckInCommand(
            LicensePlate: "51K-882.99",
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyLicensePlate_ShouldHaveError(string? plate)
    {
        var command = new ConfirmCheckInCommand(
            LicensePlate: plate!,
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.LicensePlate);
    }

    [Fact]
    public void Validate_OverLengthLicensePlate_ShouldHaveError()
    {
        var command = new ConfirmCheckInCommand(
            LicensePlate: new string('A', 25),
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.LicensePlate);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyAssignedSlot_ShouldHaveError(string? slot)
    {
        var command = new ConfirmCheckInCommand(
            LicensePlate: "51K-882.99",
            AssignedSlot: slot!,
            Confidence: 95.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.AssignedSlot);
    }

    [Fact]
    public void Validate_OverLengthAssignedSlot_ShouldHaveError()
    {
        var command = new ConfirmCheckInCommand(
            LicensePlate: "51K-882.99",
            AssignedSlot: new string('B', 35),
            Confidence: 95.0,
            AutoAccepted: true,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.AssignedSlot);
    }
}
