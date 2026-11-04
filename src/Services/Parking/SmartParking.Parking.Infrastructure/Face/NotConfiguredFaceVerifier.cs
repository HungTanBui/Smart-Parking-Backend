using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Infrastructure.Face;

/// <summary>
/// Default face verifier until the Vision-backed one is wired: every check answers NotEnrolled, so clock-ins still
/// work and simply go to manager review.
/// </summary>
public sealed class NotConfiguredFaceVerifier : IFaceVerifier
{
    public Task<FaceVerification> VerifyAsync(
        Guid staffUserId,
        IReadOnlyList<string> images,
        string? challenge,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new FaceVerification(FaceCheck.NotEnrolled, null));
}
