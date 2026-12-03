using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Identity.API.Controllers;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Infrastructure.Authentication;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

/// <summary>
/// Runs the real OIDC client against the mock provider (over a fake HTTP handler), so the whole
/// authorize → code → token → ID token validation chain is exercised without a server.
/// </summary>
public class VneidMockFlowTests
{
    private const string RedirectUri = "http://app.test/auth/vneid/callback";

    private sealed class ManualTime : TimeProvider
    {
        // Starts at the real clock because the OIDC client validates token lifetimes against it
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ProviderHandler(VneidMockProvider provider) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/.well-known/openid-configuration"))
                return Json(HttpStatusCode.OK, JsonSerializer.Serialize(provider.Discovery()));
            if (path.EndsWith("/jwks"))
                return Json(HttpStatusCode.OK, provider.JwksJson());

            var form = HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(cancellationToken));
            var idToken = provider.ExchangeCode(form["grant_type"], form["code"], form["redirect_uri"],
                form["client_id"], form["client_secret"], form["code_verifier"]);
            return idToken == null
                ? Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}")
                : Json(HttpStatusCode.OK, JsonSerializer.Serialize(new { id_token = idToken }));
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private readonly ManualTime _time = new();
    private readonly IOptions<VneidSettings> _settings = Options.Create(new VneidSettings
    {
        Mode = "Mock",
        Authority = "http://vneid.test/api/auth/vneid/mock",
        ClientId = "spacein-web",
        ClientSecret = "test-secret",
        RedirectUris = [RedirectUri]
    });
    private readonly VneidMockProvider _provider;
    private readonly VneidOidcClient _client;
    private readonly string _verifier = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public VneidMockFlowTests()
    {
        _provider = new VneidMockProvider(_settings, _time);
        _client = new VneidOidcClient(new HttpClient(new ProviderHandler(_provider)), _settings, NullLogger<VneidOidcClient>.Instance);
    }

    private string Challenge(string verifier) => Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private string Start(string nonce = "nonce-1") =>
        _provider.StartSession("spacein-web", RedirectUri, "state-1", nonce, Challenge(_verifier), "S256", "code");

    private static string CodeFrom(string redirectUrl)
    {
        var query = HttpUtility.ParseQueryString(new Uri(redirectUrl).Query);
        query["state"].Should().Be("state-1");
        return query["code"]!;
    }

    private string LoginWithPassword(string sessionId, VneidMockProvider.Citizen citizen)
    {
        var sent = _provider.SubmitPassword(sessionId, citizen.IdNumber, citizen.Password);
        return _provider.VerifyOtp(sessionId, sent.Otp);
    }

    [Fact]
    public async Task PasswordAndOtp_ShouldYieldVerifiedCitizenWithoutIdNumberOrEmail()
    {
        // Arrange
        var citizen = VneidMockProvider.Citizens[0];
        var code = CodeFrom(LoginWithPassword(Start(), citizen));

        // Act
        var info = await _client.ExchangeCodeAsync(code, _verifier, RedirectUri, "nonce-1");

        // Assert
        info.Subject.Should().Be(citizen.Subject).And.NotContain(citizen.IdNumber);
        info.FullName.Should().Be(citizen.FullName);
        info.PhoneNumber.Should().Be(citizen.PhoneNumber);
        info.Email.Should().BeNull();
        info.Birthdate.Should().Be(citizen.Birthdate);
    }

    [Fact]
    public async Task Login_ShouldCarryTheCitizensRegisteredVehicles()
    {
        // Every citizen, so both the empty and the non-empty claim go through the real token round trip
        for (var i = 0; i < VneidMockProvider.Citizens.Count; i++)
        {
            var citizen = VneidMockProvider.Citizens[i];
            var code = CodeFrom(_provider.ScanQr(Start(), i));

            var info = await _client.ExchangeCodeAsync(code, _verifier, RedirectUri, "nonce-1");

            info.Vehicles.Should().BeEquivalentTo(VneidMockProvider.VehiclesByIdNumber[citizen.IdNumber], o => o.WithStrictOrdering());
        }
    }

    [Fact]
    public async Task QrScan_ShouldYieldTheScannedCitizen()
    {
        // Act
        var code = CodeFrom(_provider.ScanQr(Start(), 1));
        var info = await _client.ExchangeCodeAsync(code, _verifier, RedirectUri, "nonce-1");

        // Assert
        info.Subject.Should().Be(VneidMockProvider.Citizens[1].Subject);
        info.Email.Should().BeNull();
    }

    [Fact]
    public async Task ReusedCode_ShouldBeRejected()
    {
        // Arrange
        var code = CodeFrom(_provider.ScanQr(Start(), 0));
        await _client.ExchangeCodeAsync(code, _verifier, RedirectUri, "nonce-1");

        // Act
        var act = () => _client.ExchangeCodeAsync(code, _verifier, RedirectUri, "nonce-1");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidTokenInvalid);
    }

    [Fact]
    public async Task WrongCodeVerifier_ShouldBeRejected()
    {
        // Arrange
        var code = CodeFrom(_provider.ScanQr(Start(), 0));

        // Act
        var act = () => _client.ExchangeCodeAsync(code, "another-verifier-another-verifier-123", RedirectUri, "nonce-1");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidTokenInvalid);
    }

    [Fact]
    public async Task NonceMismatch_ShouldBeRejected()
    {
        // Arrange
        var code = CodeFrom(_provider.ScanQr(Start("nonce-real"), 0));

        // Act
        var act = () => _client.ExchangeCodeAsync(code, _verifier, RedirectUri, "nonce-attacker");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidTokenInvalid);
    }

    [Fact]
    public async Task ExpiredCode_ShouldBeRejected()
    {
        // Arrange
        var code = CodeFrom(_provider.ScanQr(Start(), 0));
        _time.Now += VneidMockProvider.CodeLifetime + TimeSpan.FromSeconds(1);

        // Act
        var act = () => _client.ExchangeCodeAsync(code, _verifier, RedirectUri, "nonce-1");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidTokenInvalid);
    }

    [Fact]
    public async Task NotConfigured_ShouldThrowNotConfigured()
    {
        // Arrange
        var client = new VneidOidcClient(new HttpClient(), Options.Create(new VneidSettings()), NullLogger<VneidOidcClient>.Instance);

        // Act
        var act = () => client.ExchangeCodeAsync("c", "v", RedirectUri, "n");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidLoginNotConfigured);
    }

    [Fact]
    public void WrongPassword_ShouldBeRejected()
    {
        // Act
        var act = () => _provider.SubmitPassword(Start(), VneidMockProvider.Citizens[0].IdNumber, "wrong");

        // Assert
        act.Should().Throw<VneidMockException>().WithMessage("*mật khẩu không đúng*");
    }

    [Fact]
    public void FiveWrongOtps_ShouldEndTheSession()
    {
        // Arrange
        var sessionId = Start();
        var sent = _provider.SubmitPassword(sessionId, VneidMockProvider.Citizens[0].IdNumber, "Vneid@123");
        var wrong = sent.Otp == "000000" ? "111111" : "000000";
        for (var i = 1; i < VneidMockProvider.MaxOtpAttempts; i++)
        {
            FluentActions.Invoking(() => _provider.VerifyOtp(sessionId, wrong)).Should().Throw<VneidMockException>();
        }

        // Act
        var fifth = () => _provider.VerifyOtp(sessionId, wrong);
        var afterwards = () => _provider.VerifyOtp(sessionId, sent.Otp);

        // Assert
        fifth.Should().Throw<VneidMockException>().WithMessage("*quá 5 lần*");
        afterwards.Should().Throw<VneidMockException>().WithMessage("*hết hạn*");
    }

    [Fact]
    public void ExpiredOtp_ShouldBeRejected()
    {
        // Arrange
        var sessionId = Start();
        var sent = _provider.SubmitPassword(sessionId, VneidMockProvider.Citizens[0].IdNumber, "Vneid@123");
        _time.Now += VneidMockProvider.OtpLifetime + TimeSpan.FromSeconds(1);

        // Act
        var act = () => _provider.VerifyOtp(sessionId, sent.Otp);

        // Assert
        act.Should().Throw<VneidMockException>().WithMessage("*hết hạn*");
    }

    [Fact]
    public void Resend_ShouldWaitThreeMinutesButSmsIsAllowed()
    {
        // Arrange
        var sessionId = Start();
        _provider.SubmitPassword(sessionId, VneidMockProvider.Citizens[0].IdNumber, "Vneid@123");

        // Act
        var tooEarly = () => _provider.ResendOtp(sessionId, viaSms: false);
        var sms = _provider.ResendOtp(sessionId, viaSms: true);
        _time.Now += VneidMockProvider.ResendCooldown;
        var later = _provider.ResendOtp(sessionId, viaSms: false);

        // Assert
        tooEarly.Should().Throw<VneidMockException>().WithMessage("*chờ*");
        sms.Channel.Should().Be("sms");
        later.Channel.Should().Be("app");
        later.Otp.Should().MatchRegex("^[0-9]{6}$");
    }

    [Theory]
    [InlineData("other-client", RedirectUri, "S256")]
    [InlineData("spacein-web", "http://evil.test/cb", "S256")]
    [InlineData("spacein-web", RedirectUri, "plain")]
    public void StartSession_WithBadParameters_ShouldBeRejected(string clientId, string redirectUri, string method)
    {
        // Act
        var act = () => _provider.StartSession(clientId, redirectUri, "s", "n", Challenge(_verifier), method, "code");

        // Assert
        act.Should().Throw<VneidMockException>();
    }

    [Fact]
    public void Cancel_ShouldReturnAccessDeniedToRegisteredRedirect()
    {
        // Act
        var url = _provider.CancelUrl(Start());

        // Assert
        url.Should().StartWith(RedirectUri).And.Contain("error=access_denied").And.Contain("state=state-1");
    }

    [Theory]
    [InlineData("Production", "Mock", false)]
    [InlineData("Development", "Oidc", false)]
    [InlineData("Development", "Mock", true)]
    public void MockController_ShouldOnlyExistInDevelopmentWithMockMode(string environment, string mode, bool enabled)
    {
        // Arrange
        var settings = Options.Create(new VneidSettings
        {
            Mode = mode, Authority = _settings.Value.Authority, ClientId = "spacein-web", ClientSecret = "s", RedirectUris = [RedirectUri]
        });
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(environment);
        var controller = new VneidMockController(new VneidMockProvider(settings, _time), env.Object);

        // Act
        var discovery = controller.Discovery();
        var page = controller.Authorize("code", "spacein-web", RedirectUri, "s", "n", Challenge(_verifier), "S256");

        // Assert
        if (enabled)
        {
            discovery.Should().BeOfType<OkObjectResult>();
            page.Should().BeOfType<ContentResult>().Which.Content.Should().Contain("KHÔNG phải VNeID thật");
        }
        else
        {
            discovery.Should().BeOfType<NotFoundResult>();
            page.Should().BeOfType<NotFoundResult>();
        }
    }
}
