using System.Net;
using System.Net.Http.Json;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Tests.Infrastructure;

namespace SmartParking.Identity.Tests;

/// <summary>
/// Uses the REAL GoogleTokenValidator (no fake), with different ClientId configurations.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public class GoogleConfigurationTests
{
    // 9
    [Fact]
    public async Task S09_MissingGoogleClientId_ReturnsNotConfiguredErrorCode()
    {
        await using var factory = new IdentityApiFactory { UseRealGoogleValidator = true, GoogleClientId = "" };
        await factory.InitializeAsync();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/google", new { idToken = "any-token" });
        var body = await response.Content.ReadAsStringAsync();

        // A server misconfiguration is a 500, but the body still names it so the client can explain it
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var root = System.Text.Json.JsonDocument.Parse(body).RootElement;
        Assert.Equal(ErrorCodes.GoogleNotConfigured, root.GetProperty("errorCode").GetString());
        Assert.Equal(AuthMessages.GoogleLoginNotConfigured, root.GetProperty("message").GetString());
    }

    // 8 (real validator) - garbage token is rejected by Google.Apis.Auth without a 500
    [Theory]
    [InlineData("not-a-real-token")]
    [InlineData("eyJhbGciOiJSUzI1NiIsImtpZCI6IngifQ.eyJzdWIiOiIxIn0.c2ln")]
    public async Task S08c_RealValidator_GarbageToken_Returns401(string idToken)
    {
        await using var factory = new IdentityApiFactory
        {
            UseRealGoogleValidator = true,
            GoogleClientId = "test-client-id.apps.googleusercontent.com"
        };
        await factory.InitializeAsync();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/google", new { idToken });
        var message = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync())
            .RootElement.GetProperty("message").GetString();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(AuthMessages.GoogleTokenInvalid, message);
    }
}
