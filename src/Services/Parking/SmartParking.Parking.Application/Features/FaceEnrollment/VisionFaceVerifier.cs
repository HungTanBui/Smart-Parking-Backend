using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.FaceEnrollment;

/// <summary>
/// Face check at clock-in / clock-out: the staff member's approved template (decrypted here, never logged) against
/// the frames, through the Vision service. Throws FaceServiceUnavailableException when Vision is down – the clock-in
/// handler turns that into FaceCheck.Unavailable and still records the attendance.
/// </summary>
public sealed class VisionFaceVerifier(
    IFaceEnrollmentRepository enrollments,
    IFaceTemplateProtector protector,
    IVisionFaceClient vision) : IFaceVerifier
{
    private const string LivenessFailed = "LIVENESS_FAILED";
    private const string TemplateInvalid = "TEMPLATE_INVALID";

    public async Task<FaceVerification> VerifyAsync(
        Guid staffUserId,
        IReadOnlyList<string> images,
        string? challenge,
        CancellationToken cancellationToken = default)
    {
        var enrollment = await enrollments.GetLatestApprovedByStaffAsync(staffUserId, cancellationToken);
        var template = enrollment?.EncryptedTemplate is { } encrypted ? protector.Unprotect(encrypted) : null;
        if (template == null)
        {
            return new FaceVerification(FaceCheck.NotEnrolled, null);
        }

        var result = await vision.VerifyAsync(images, template, challenge, cancellationToken);
        return Map(result);
    }

    public static FaceVerification Map(VisionFaceVerification result) => result switch
    {
        { Matched: true } => new FaceVerification(FaceCheck.Matched, result.Score),
        { ErrorCode: LivenessFailed } => new FaceVerification(FaceCheck.LivenessFailed, result.Score),
        // The template comes from another model version (or is broken) → the person has to enroll again
        { ErrorCode: TemplateInvalid } => new FaceVerification(FaceCheck.NotEnrolled, null),
        _ => new FaceVerification(FaceCheck.Mismatch, result.Score),
    };
}
