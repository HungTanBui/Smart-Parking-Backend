using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Application.Interfaces;

public sealed record FaceVerification(FaceCheck Result, double? Score);

public interface IFaceVerifier
{
    /// <summary>
    /// Verifies captured face images for a staff user against an approved enrollment.
    /// </summary>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="images">The captured data URL images.</param>
    /// <param name="challenge">The optional liveness challenge.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The face verification result and optional score.</returns>
    Task<FaceVerification> VerifyAsync(
        Guid staffUserId,
        IReadOnlyList<string> images,
        string? challenge,
        CancellationToken cancellationToken = default);
}
