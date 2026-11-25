using System.Collections.Concurrent;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>
/// Stands in for the Vision-backed face verifier in API tests. Default answer: Matched (score 0.8).
/// Call <see cref="Reset"/> after changing it (the factory is shared by the whole collection).
/// </summary>
public sealed class FakeFaceVerifier : IFaceVerifier
{
    public FaceVerification Answer { get; set; } = new(FaceCheck.Matched, 0.8);

    /// <summary>When set, VerifyAsync throws it (to test that the AI being down never blocks a clock-in).</summary>
    public Exception? Throw { get; set; }

    public ConcurrentQueue<(Guid StaffUserId, int ImageCount, string? Challenge)> Calls { get; } = new();

    public Task<FaceVerification> VerifyAsync(
        Guid staffUserId,
        IReadOnlyList<string> images,
        string? challenge,
        CancellationToken cancellationToken = default)
    {
        Calls.Enqueue((staffUserId, images.Count, challenge));
        if (Throw != null)
        {
            throw Throw;
        }

        return Task.FromResult(Answer);
    }

    public void Reset()
    {
        Answer = new FaceVerification(FaceCheck.Matched, 0.8);
        Throw = null;
        Calls.Clear();
    }
}
