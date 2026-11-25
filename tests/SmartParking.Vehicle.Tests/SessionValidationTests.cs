using System.Net;
using SmartParking.Shared.Contracts.Auth;
using SmartParking.Shared.Infrastructure.Authentication;
using SmartParking.Vehicle.Tests.Infrastructure;

namespace SmartParking.Vehicle.Tests;

[Collection(VehicleApiCollection.Name)]
public class SessionValidationTests : VehicleApiTestBase
{
    public SessionValidationTests(VehicleApiFactory factory) : base(factory) { }

    // 10
    [Fact]
    public async Task S10_TokenOfReplacedSession_Returns401SessionTerminated()
    {
        var user = NewUser();
        var oldToken = user.Token;
        await AddVehicleOkAsync(user);

        // Logging in elsewhere replaces the session
        var newToken = LoginAgain(user);

        var old = await GetWithTokenAsync<object>(ListUrl, oldToken);
        Assert.Equal(HttpStatusCode.Unauthorized, old.Status);
        Assert.Equal(JwtSessionAuthenticationExtensions.SessionTerminatedCode, old.ErrorCode);
        Assert.Equal("Tài khoản của bạn đã được đăng nhập từ một thiết bị hoặc vị trí khác. Phiên làm việc này đã kết thúc.", old.Message);

        var fresh = await GetWithTokenAsync<List<VehicleData>>(ListUrl, newToken);
        Assert.Equal(HttpStatusCode.OK, fresh.Status);
        Assert.Single(fresh.Data!);
    }

    [Fact]
    public async Task TokenOfUnknownSession_Returns401()
    {
        var user = NewUser();
        // A session the store never saw (e.g. logged out)
        var token = Factory.CreateToken(user.UserId, Guid.NewGuid());

        var result = await GetWithTokenAsync<object>(ListUrl, token);

        Assert.Equal(HttpStatusCode.Unauthorized, result.Status);
        Assert.Equal(JwtSessionAuthenticationExtensions.SessionTerminatedCode, result.ErrorCode);
    }

    // Redis down + flag off (default) -> 503, fail-closed
    [Fact]
    public async Task RedisUnavailable_FlagOff_Returns500()
    {
        var user = NewUser();
        Factory.Sessions.Unavailable = true;
        try
        {
            var result = await GetAsync<object>(ListUrl, user);

            Assert.Equal(HttpStatusCode.InternalServerError, result.Status);
            Assert.Equal(JwtSessionAuthenticationExtensions.SessionUnavailableCode, result.ErrorCode);
            Assert.Equal("Không kiểm tra được phiên đăng nhập. Vui lòng thử lại sau.", result.Message);
        }
        finally
        {
            Factory.Sessions.Unavailable = false;
        }
    }

    // Redis down + flag on -> request accepted (warning logged)
    [Fact]
    public async Task RedisUnavailable_FlagOn_RequestAccepted()
    {
        await using var factory = new VehicleApiFactory { AllowWhenRedisUnavailable = true, ResetDatabase = false };
        await factory.InitializeAsync();
        var client = factory.CreateClient();

        var userId = Guid.NewGuid();
        // Even a token whose session was never stored passes: validity cannot be checked
        var token = factory.CreateToken(userId, Guid.NewGuid());
        factory.Sessions.Unavailable = true;

        using var request = new HttpRequestMessage(HttpMethod.Get, ListUrl);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Still requires a valid JWT
        using var noToken = await client.GetAsync(ListUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);
    }

    // The flag only matters when Redis is down: a terminated session is still rejected
    [Fact]
    public async Task FlagOn_RedisUp_TerminatedSession_StillRejected()
    {
        await using var factory = new VehicleApiFactory { AllowWhenRedisUnavailable = true, ResetDatabase = false };
        await factory.InitializeAsync();
        var client = factory.CreateClient();

        var userId = Guid.NewGuid();
        var oldToken = factory.CreateToken(userId, factory.Sessions.StartSession(userId));
        factory.Sessions.StartSession(userId);

        using var request = new HttpRequestMessage(HttpMethod.Get, ListUrl);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", oldToken);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void RedisSessionValidator_ReadsSessionIdFromIdentityJson()
    {
        var sessionId = Guid.NewGuid();
        var json = $"{{\"SessionId\":\"{sessionId}\",\"IpAddress\":\"::1\",\"RefreshToken\":\"x\"}}";

        Assert.True(RedisSessionValidator.TryReadSessionId(json, out var read));
        Assert.Equal(sessionId, read);
        Assert.False(RedisSessionValidator.TryReadSessionId("not json", out _));
        Assert.False(RedisSessionValidator.TryReadSessionId("{\"sessionId\":\"abc\"}", out _));
        Assert.Equal($"session:user:{sessionId}", SessionCacheContract.ForUser(sessionId));
    }
}
