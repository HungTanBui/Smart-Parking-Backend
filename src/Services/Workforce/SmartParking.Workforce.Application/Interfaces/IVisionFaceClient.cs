namespace SmartParking.Workforce.Application.Interfaces;

/// <summary>Result of the Vision face enrollment: a template, or the reason the frames cannot be used.</summary>
public sealed record VisionFaceEnrollment(string? Template, int ImageCount, string? ErrorCode, string? Message);

/// <summary>Result of the Vision face verification; a failed liveness check comes back as errorCode LIVENESS_FAILED.</summary>
/// <param name="Matched">Whether the face matches the enrolled template.</param>
/// <param name="Score">Similarity score; null when Vision gave none.</param>
/// <param name="ErrorCode">Why the face was not accepted; null when matched.</param>
public sealed record VisionFaceVerification(bool Matched, double? Score, string? ErrorCode);

/// <summary>Face box in the checked image (pixels).</summary>
public sealed record VisionFaceBox(double X, double Y, double Width, double Height);

/// <summary>Pose check of one frame for the guided capture (no face template involved).</summary>
public sealed record VisionFacePose(
    bool FaceFound,
    string? Issue,
    double? Yaw,
    bool Frontal,
    VisionFaceBox? Box,
    int ImageWidth,
    int ImageHeight,
    string Message);

/// <summary>
/// The AI vision-service face API (POST /api/v1/faces/enroll | verify | check). Frames are data URLs. A frame the AI
/// cannot use is a normal result (ErrorCode); the service being down or misconfigured throws
/// FaceServiceUnavailableException.
/// </summary>
public interface IVisionFaceClient
{
    Task<VisionFaceEnrollment> EnrollAsync(IReadOnlyList<string> images, string? challenge, CancellationToken cancellationToken);

    Task<VisionFaceVerification> VerifyAsync(
        IReadOnlyList<string> images,
        string template,
        string? challenge,
        CancellationToken cancellationToken);

    Task<VisionFacePose> CheckAsync(string image, CancellationToken cancellationToken);
}
