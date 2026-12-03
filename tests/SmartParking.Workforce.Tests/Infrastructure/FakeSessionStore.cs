using System.Collections.Concurrent;
using SmartParking.Shared.Infrastructure.Authentication;

namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>
/// Stands in for Identity's Redis session store: one current session per user.
/// Set <see cref="Unavailable"/> to simulate Redis being down.
/// </summary>
public class FakeSessionStore : ISessionValidator
{
    private readonly ConcurrentDictionary<Guid, Guid> _currentSessions = new();

    public bool Unavailable { get; set; }

    /// <summary>Starts a new session for the user, replacing any previous one (like logging in again).</summary>
    public Guid StartSession(Guid userId)
    {
        var sessionId = Guid.NewGuid();
        _currentSessions[userId] = sessionId;
        return sessionId;
    }

    public Task<SessionValidationResult> ValidateAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (Unavailable)
            return Task.FromResult(SessionValidationResult.Unavailable);

        var valid = _currentSessions.TryGetValue(userId, out var current) && current == sessionId;
        return Task.FromResult(valid ? SessionValidationResult.Valid : SessionValidationResult.Terminated);
    }
}
