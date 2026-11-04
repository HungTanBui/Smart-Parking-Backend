using System.Collections.Concurrent;
using SmartParking.Parking.Application.Features.FaceEnrollment;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>
/// Stands in for the vision-service face API in API tests. Defaults: enroll returns a template, verify matches,
/// check sees a frontal face. Call <see cref="Reset"/> after changing it (the factory is shared).
/// </summary>
public sealed class FakeVisionFaceClient : IVisionFaceClient
{
    public const string Template = "sface-2021dec.AAAAPw==";

    public VisionFaceEnrollment EnrollAnswer { get; set; } = DefaultEnroll;
    public VisionFaceVerification VerifyAnswer { get; set; } = DefaultVerify;
    public VisionFacePose CheckAnswer { get; set; } = DefaultCheck;

    /// <summary>When true every call throws as if the service were down.</summary>
    public bool Down { get; set; }

    public ConcurrentQueue<(string Method, int ImageCount, string? Template, string? Challenge)> Calls { get; } = new();

    private static VisionFaceEnrollment DefaultEnroll => new(Template, 3, null, "ok");
    private static VisionFaceVerification DefaultVerify => new(true, 0.8, true, true, null);
    private static VisionFacePose DefaultCheck => new(true, null, 0.02, true, new VisionFaceBox(10, 20, 150, 180), 480, 360, "ok");

    public Task<VisionFaceEnrollment> EnrollAsync(IReadOnlyList<string> images, string? challenge, CancellationToken cancellationToken)
    {
        Record("enroll", images.Count, null, challenge);
        return Task.FromResult(EnrollAnswer);
    }

    public Task<VisionFaceVerification> VerifyAsync(
        IReadOnlyList<string> images,
        string template,
        string? challenge,
        CancellationToken cancellationToken)
    {
        Record("verify", images.Count, template, challenge);
        return Task.FromResult(VerifyAnswer);
    }

    public Task<VisionFacePose> CheckAsync(string image, CancellationToken cancellationToken)
    {
        Record("check", 1, null, null);
        return Task.FromResult(CheckAnswer);
    }

    public void Reset()
    {
        EnrollAnswer = DefaultEnroll;
        VerifyAnswer = DefaultVerify;
        CheckAnswer = DefaultCheck;
        Down = false;
        Calls.Clear();
    }

    private void Record(string method, int count, string? template, string? challenge)
    {
        if (Down)
        {
            throw new FaceServiceUnavailableException();
        }

        Calls.Enqueue((method, count, template, challenge));
    }
}
