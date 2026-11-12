using SmartParking.Shared.Contracts.Auth;

namespace SmartParking.Shared.Infrastructure.Authentication;

/// <summary>
/// Redis key format of the single active login session written by Identity
/// (value = JSON with a "SessionId" property). Every service validating sessions
/// must use these keys so the format cannot drift.
/// </summary>
public static class SessionKeys
{
    public const string UserSessionPrefix = SessionCacheContract.UserSessionPrefix;

    public static string ForUser(Guid userId) => SessionCacheContract.ForUser(userId);
}
