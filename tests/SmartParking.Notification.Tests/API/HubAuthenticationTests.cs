using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SmartParking.Notification.Tests.API;

/// <summary>
/// Boots the real Notification API in memory. The DB connection string is invalid on purpose so the startup
/// migration fails fast (it is caught and logged); none of these requests touch the database.
/// </summary>
public class NotificationApiFactory : WebApplicationFactory<Program>
{
    public NotificationApiFactory()
    {
        // Read by Program before the host is built, so it has to be an environment variable.
        Environment.SetEnvironmentVariable("ConnectionStrings__NotificationDb", "Invalid Keyword=1");
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("JwtSettings__Secret")))
        {
            Environment.SetEnvironmentVariable("JwtSettings__Secret", "test-secret-test-secret-test-secret-1234");
        }
    }
}

/// <summary>
/// The hub and the REST API refuse anonymous callers.
/// </summary>
public class HubAuthenticationTests : IClassFixture<NotificationApiFactory>
{
    private readonly HttpClient _client;

    public HubAuthenticationTests(NotificationApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Negotiate_WithoutToken_ShouldReturn401()
    {
        var response = await _client.PostAsync("/hubs/notifications/negotiate?negotiateVersion=1", null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Negotiate_WithInvalidQueryToken_ShouldReturn401()
    {
        var response = await _client.PostAsync("/hubs/notifications/negotiate?negotiateVersion=1&access_token=not-a-jwt", null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("/api/v1/notifications")]
    [InlineData("/api/v1/notifications/unread-count")]
    [InlineData("/api/v1/notifications/preferences")]
    public async Task RestEndpoints_WithoutToken_ShouldReturn401(string path)
    {
        var response = await _client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
