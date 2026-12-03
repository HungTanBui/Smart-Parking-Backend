using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Tests.Infrastructure;
using SmartParking.Shared.Contracts.Auth;
using SmartParking.Shared.Infrastructure.Authentication;
using StackExchange.Redis;

namespace SmartParking.Identity.Tests;

/// <summary>
/// Contract between Identity (writes the single active session to Redis) and the shared
/// RedisSessionValidator used by other services (Vehicle, ...). If Identity changes the key
/// or the JSON shape, these tests fail.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public class SessionContractTests : ApiTestBase
{
    public SessionContractTests(IdentityApiFactory factory) : base(factory) { }

    [Fact]
    public void SessionJsonWrittenByIdentity_IsReadableBySharedValidator()
    {
        var session = new UserSessionModel
        {
            SessionId = Guid.NewGuid(),
            IpAddress = "127.0.0.1",
            DeviceInfo = "test",
            LoggedInAt = DateTime.UtcNow,
            RefreshToken = "refresh",
            RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(7)
        };

        // Same serialization as UserSessionService
        var json = JsonSerializer.Serialize(session);

        Assert.True(RedisSessionValidator.TryReadSessionId(json, out var sessionId));
        Assert.Equal(session.SessionId, sessionId);
        Assert.Equal("session:user:", SessionCacheContract.UserSessionPrefix);
    }

    [Fact]
    public async Task LoginThroughIdentity_SessionInRedis_ValidatedBySharedValidator()
    {
        var redis = Factory.Services.GetRequiredService<IConnectionMultiplexer>();
        if (!redis.IsConnected)
        {
            // Without Redis Identity keeps sessions in its own memory; the JSON contract test above still runs.
            return;
        }

        var email = NewEmail("contract");
        var sub = NewSub();
        var first = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Contract User", null));
        Assert.Equal(HttpStatusCode.OK, first.Status);

        var userId = first.Data!.User.UserId;
        var firstSession = ReadSessionId(first.Data.AccessToken);

        // The test Redis connection uses defaultDatabase=15, the same db Identity writes to in tests
        var validator = new RedisSessionValidator(redis, NullLogger<RedisSessionValidator>.Instance);
        Assert.True(await Factory.RedisDb()!.KeyExistsAsync(SessionCacheContract.ForUser(userId)));
        Assert.Equal(SessionValidationResult.Valid, await validator.ValidateAsync(userId, firstSession));

        // Logging in again replaces the session: the old one is terminated for every service
        var second = await GoogleLoginAsync(new GoogleUserInfo(sub, email, true, "Contract User", null));
        var secondSession = ReadSessionId(second.Data!.AccessToken);

        Assert.Equal(SessionValidationResult.Terminated, await validator.ValidateAsync(userId, firstSession));
        Assert.Equal(SessionValidationResult.Valid, await validator.ValidateAsync(userId, secondSession));

        // Logout removes it
        await PostAsync<object>("/api/auth/logout", new { }, second.Data.AccessToken);
        Assert.Equal(SessionValidationResult.Terminated, await validator.ValidateAsync(userId, secondSession));
    }

    private static Guid ReadSessionId(string accessToken)
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        return Guid.Parse(jwt.Claims.First(c => c.Type == "sessionId").Value);
    }
}
