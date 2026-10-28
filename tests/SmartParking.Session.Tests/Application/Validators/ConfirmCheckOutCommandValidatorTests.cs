using FluentValidation.TestHelper;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using Xunit;

namespace SmartParking.Session.Tests.Application.Validators;

/// <summary>
/// Unit tests for <see cref="ConfirmCheckOutCommandValidator"/>.
/// </summary>
public class ConfirmCheckOutCommandValidatorTests
{
    private readonly ConfirmCheckOutCommandValidator _validator = new();

    [Fact]
    public void Validate_ValidCommand_ShouldNotHaveAnyErrors()
    {
        var command = new ConfirmCheckOutCommand(
            SessionId: Guid.NewGuid(),
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            TotalFeeVnd: 30_000,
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
    public void Validate_EmptyExitLicensePlate_ShouldHaveError(string? exitPlate)
    {
        var command = new ConfirmCheckOutCommand(
            SessionId: Guid.NewGuid(),
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: exitPlate!,
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.ExitLicensePlate);
    }

    [Fact]
    public void Validate_OverLengthExitLicensePlate_ShouldHaveError()
    {
        var command = new ConfirmCheckOutCommand(
            SessionId: Guid.NewGuid(),
            EntryLicensePlate: "51K-882.99",
            ExitLicensePlate: new string('C', 25),
            AssignedSlot: "G-A01",
            Confidence: 95.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.ExitLicensePlate);
    }
}
