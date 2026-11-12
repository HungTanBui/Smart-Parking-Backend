using SmartParking.Vehicle.Application.Interfaces;
using System.Collections.Concurrent;

namespace SmartParking.Vehicle.Tests.Infrastructure;

/// <summary>
/// In-memory fake of <see cref="IUserLookupService"/> for integration testing.
/// </summary>
public class FakeUserLookupService : IUserLookupService
{
    private readonly ConcurrentDictionary<string, UserLookupResult> _byEmail = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<Guid, UserLookupResult> _byId = new();

    /// <summary>
    /// Registers a test user into the fake store.
    /// </summary>
    public void RegisterUser(Guid userId, string email, string fullName, string? phoneNumber = null, bool isActive = true, string role = "User")
    {
        var result = new UserLookupResult(userId, email, fullName, phoneNumber, isActive, role);
        _byEmail[email] = result;
        _byId[userId] = result;
    }

    /// <inheritdoc/>
    public Task<UserLookupResult?> FindUserByEmailAsync(string email, CancellationToken ct = default)
    {
        _byEmail.TryGetValue(email.Trim(), out var result);
        return Task.FromResult(result);
    }

    /// <inheritdoc/>
    public Task<UserLookupResult?> FindUserByIdAsync(Guid userId, CancellationToken ct = default)
    {
        _byId.TryGetValue(userId, out var result);
        return Task.FromResult(result);
    }
}

