using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Infrastructure.Authentication;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class VneidOidcClientEdgeCaseTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        /// <summary>Routes HTTP requests to the in-process provider stub.</summary>
        /// <param name="request">The HTTP request.</param>
        /// <param name="cancellationToken">The caller token.</param>
        /// <returns>The stub response.</returns>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }

    /// <summary>Checks signed tokens reject missing identity claims and mismatched nonces.</summary>
    /// <param name="scenario">The token variation.</param>
    /// <returns>The exchange assertion task.</returns>
    [Theory]
    [InlineData("valid")]
    [InlineData("missingSubject")]
    [InlineData("blankName")]
    [InlineData("wrongNonce")]
    [InlineData("malformedVehicles")]
    [InlineData("missingVehicles")]
    [InlineData("nullVehicles")]
    [InlineData("nullPhone")]
    [InlineData("singleVehicle")]
    public async Task ExchangeCode_SignedToken_ValidatesIdentityNonceAndOptionalVehicles(string scenario)
    {
        using var rsa = RSA.Create(2048); var key = new RsaSecurityKey(rsa) { KeyId = "test-key" }; var publicKey = rsa.ExportParameters(false);
        var claims = new Dictionary<string, object?>
        {
            ["iss"] = "https://provider.test", ["aud"] = "client", ["exp"] = EpochTime.GetIntDate(DateTime.UtcNow.AddMinutes(5)),
            ["sub"] = "subject", ["name"] = "Test User", ["nonce"] = "nonce", ["phone_number"] = "0900000000",
            ["email"] = "user@example.test", ["birthdate"] = "2000-01-01"
        };
        if (scenario == "missingSubject") claims.Remove("sub");
        if (scenario == "blankName") claims["name"] = " ";
        if (scenario == "wrongNonce") claims["nonce"] = "other";
        if (scenario == "nullPhone") claims["phone_number"] = null;
        if (scenario == "malformedVehicles") claims["vehicles"] = "not-an-array";
        else if (scenario == "nullVehicles") claims["vehicles"] = JsonSerializer.Deserialize<JsonElement>("null");
        else if (scenario != "missingVehicles") claims["vehicles"] = JsonSerializer.Deserialize<JsonElement>(scenario == "singleVehicle" ? """{"plateNumber":"51A12345","vehicleType":"Car"}""" : """[{"plateNumber":"51A12345","vehicleType":"Car"}]""");
        var token = new JsonWebTokenHandler().CreateToken(JsonSerializer.Serialize(claims), new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        var jwks = JsonSerializer.Serialize(new { keys = new[] { new { kty = "RSA", kid = "test-key", e = Base64UrlEncoder.Encode(publicKey.Exponent!), n = Base64UrlEncoder.Encode(publicKey.Modulus!) } } });
        string? form = null; var paths = new List<string>();
        using var http = new HttpClient(new StubHandler(async (request, ct) =>
        {
            paths.Add(request.RequestUri!.AbsolutePath);
            string body;
            if (request.Method == HttpMethod.Post) { form = await request.Content!.ReadAsStringAsync(ct); body = JsonSerializer.Serialize(new { id_token = token }); }
            else body = request.RequestUri.AbsolutePath == "/keys" ? jwks : """{"issuer":"https://provider.test","token_endpoint":"https://provider.test/token","jwks_uri":"https://provider.test/keys"}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        }));
        var client = new VneidOidcClient(http, Options.Create(new VneidSettings { Mode = "Oidc", Authority = "https://provider.test/", ClientId = "client", ClientSecret = "secret" }), NullLogger<VneidOidcClient>.Instance);
        var act = () => client.ExchangeCodeAsync("authorization-code", "pkce-verifier", "https://app.test/callback", "nonce");
        if (scenario is "missingSubject" or "blankName" or "wrongNonce")
            (await act.Should().ThrowAsync<UnauthorizedException>()).Which.ErrorCode.Should().Be(ErrorCodes.VneidTokenInvalid);
        else
        {
            var result = await act(); result.Subject.Should().Be("subject"); result.FullName.Should().Be("Test User");
            result.PhoneNumber.Should().Be(scenario == "nullPhone" ? null : "0900000000"); result.Email.Should().Be("user@example.test"); result.Birthdate.Should().Be("2000-01-01");
            result.Vehicles.Should().HaveCount(scenario is "malformedVehicles" or "missingVehicles" or "nullVehicles" ? 0 : 1);
        }
        paths.Should().Equal("/.well-known/openid-configuration", "/keys", "/token");
        form.Should().Contain("code=authorization-code").And.Contain("code_verifier=pkce-verifier").And.Contain("client_id=client").And.Contain("grant_type=authorization_code");
    }

    /// <summary>Checks discovery failures become the stable authentication error instead of leaking provider details.</summary>
    /// <param name="scenario">The failure mode.</param>
    /// <returns>The exchange assertion task.</returns>
    [Theory]
    [InlineData("http")]
    [InlineData("json")]
    [InlineData("missingProperty")]
    [InlineData("cancelled")]
    [InlineData("disabled")]
    public async Task ExchangeCode_ProviderFailure_MapsErrorAndPreservesCancellation(string scenario)
    {
        var calls = 0;
        using var http = new HttpClient(new StubHandler((_, _) =>
        {
            calls++;
            if (scenario == "cancelled") throw new OperationCanceledException();
            return Task.FromResult(new HttpResponseMessage(scenario == "http" ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK) { Content = new StringContent(scenario == "json" ? "{" : "{}") });
        }));
        var settings = scenario == "disabled" ? new VneidSettings() : new VneidSettings { Mode = "Oidc", Authority = "https://provider.test", ClientId = "client" };
        var client = new VneidOidcClient(http, Options.Create(settings), NullLogger<VneidOidcClient>.Instance);
        var act = () => client.ExchangeCodeAsync("code", "verifier", "https://app.test/callback", "nonce");
        if (scenario == "disabled") { (await act.Should().ThrowAsync<ServiceUnavailableException>()).Which.ErrorCode.Should().Be(ErrorCodes.VneidNotConfigured); calls.Should().Be(0); }
        else if (scenario == "cancelled") await act.Should().ThrowAsync<OperationCanceledException>();
        else (await act.Should().ThrowAsync<UnauthorizedException>()).Which.ErrorCode.Should().Be(ErrorCodes.VneidTokenInvalid);
    }

    /// <summary>Covers null-element vehicles claim and null-value claim entry in <see cref="VneidOidcClient"/>.</summary>
    [Fact]
    public void VehiclesAndClaim_WithNullBoxedElementAndNullValue_ReturnEmptyAndNull()
    {
        var client = new VneidOidcClient(new HttpClient(), Options.Create(new VneidSettings()), NullLogger<VneidOidcClient>.Instance);
        var vehiclesMethod = typeof(VneidOidcClient).GetMethod("Vehicles", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var claimMethod = typeof(VneidOidcClient).GetMethod("Claim", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

        var claims = new Dictionary<string, object>
        {
            ["vehicles"] = JsonSerializer.Deserialize<JsonElement>("null"),
            ["phone_number"] = null!
        };

        var vehicles = (IReadOnlyList<SmartParking.Identity.Application.Interfaces.Auth.VneidVehicle>)vehiclesMethod.Invoke(client, [claims])!;
        vehicles.Should().BeEmpty();

        var phone = (string?)claimMethod.Invoke(null, [claims, "phone_number"]);
        phone.Should().BeNull();
    }
}
