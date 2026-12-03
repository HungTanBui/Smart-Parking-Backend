using FluentValidation.TestHelper;
using SmartParking.Workforce.Application.Features.StaffAttendance;

namespace SmartParking.Workforce.Tests.Shifts;

public sealed class StaffAttendanceValidatorTests
{
    /// <summary>
    /// Verifies clock evidence rejects malformed data URLs and oversized decoded images.
    /// </summary>
    [Fact]
    public void ClockInValidator_InvalidFaceImages_HasFaceImagesError()
    {
        var oversized = Convert.ToBase64String(new byte[(2 * 1024 * 1024) + 1]);
        var validator = new ClockInCommandValidator();

        var malformed = validator.TestValidate(Command(["not-a-data-url"]));
        var tooLarge = validator.TestValidate(Command([$"data:image/jpeg;base64,{oversized}"]));

        malformed.ShouldHaveValidationErrorFor("faceImages");
        tooLarge.ShouldHaveValidationErrorFor("faceImages");
    }

    /// <summary>
    /// Verifies optional face images accept null and valid image data URLs.
    /// </summary>
    [Fact]
    public void ClockInValidator_OptionalOrValidFaceImages_HasNoFaceImagesError()
    {
        var validator = new ClockInCommandValidator();

        validator.TestValidate(Command(null)).ShouldNotHaveValidationErrorFor(x => x.FaceImages);
        validator.TestValidate(Command(["data:image/png;base64,AQ=="]))
            .ShouldNotHaveValidationErrorFor(x => x.FaceImages);
    }

    /// <summary>
    /// Verifies a correction requires at least one requested time and a sufficiently long reason.
    /// </summary>
    [Fact]
    public void SubmitCorrectionValidator_MissingTimesAndShortReason_HasErrors()
    {
        var validator = new SubmitCorrectionCommandValidator();
        var command = new SubmitCorrectionCommand(Guid.NewGuid(), Guid.NewGuid(), null, null, "bad");

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor("requestedClockIn");
        result.ShouldHaveValidationErrorFor(x => x.Reason);
    }

    /// <summary>
    /// Creates a valid clock-in command with the supplied image collection.
    /// </summary>
    /// <param name="images">The optional image collection.</param>
    /// <returns>The clock-in command.</returns>
    private static ClockInCommand Command(IReadOnlyList<string>? images) => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        10.7m,
        106.6m,
        images,
        "turnLeft");
}
