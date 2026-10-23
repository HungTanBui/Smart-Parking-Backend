using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SmartParking.Identity.Infrastructure.Authentication;

namespace SmartParking.Identity.API.Controllers;

/// <summary>
/// Fake VNeID provider (OpenID Connect) so the VNeID login can be demoed without an agreement with the
/// Ministry of Public Security. Every action returns 404 unless the app runs in Development with VneidSettings:Mode=Mock.
/// </summary>
[ApiController]
[Route("api/auth/vneid/mock")]
[ApiExplorerSettings(IgnoreApi = true)]
public class VneidMockController : ControllerBase
{
    public record SessionRequest(string SessionId);
    public record PasswordRequest(string SessionId, string? IdNumber, string? Password);
    public record ResendRequest(string SessionId, bool ViaSms);
    public record OtpRequest(string SessionId, string? Otp);
    public record QrRequest(string SessionId, int CitizenIndex);

    private readonly VneidMockProvider _provider;
    private readonly VneidSettings _settings;
    private readonly IWebHostEnvironment _environment;

    public VneidMockController(VneidMockProvider provider, IOptions<VneidSettings> settings, IWebHostEnvironment environment)
    {
        _provider = provider;
        _settings = settings.Value;
        _environment = environment;
    }

    private bool Enabled => _environment.IsDevelopment() && _settings.IsMock && _settings.IsEnabled;

    [HttpGet(".well-known/openid-configuration")]
    public IActionResult Discovery() => Enabled ? Ok(_provider.Discovery()) : NotFound();

    [HttpGet("jwks")]
    public IActionResult Jwks() => Enabled ? Content(_provider.JwksJson(), "application/json") : NotFound();

    [HttpGet("authorize")]
    public IActionResult Authorize(
        [FromQuery(Name = "response_type")] string? responseType,
        [FromQuery(Name = "client_id")] string? clientId,
        [FromQuery(Name = "redirect_uri")] string? redirectUri,
        [FromQuery] string? state,
        [FromQuery] string? nonce,
        [FromQuery(Name = "code_challenge")] string? codeChallenge,
        [FromQuery(Name = "code_challenge_method")] string? codeChallengeMethod)
    {
        if (!Enabled) return NotFound();

        string sessionId;
        try
        {
            sessionId = _provider.StartSession(clientId, redirectUri, state, nonce, codeChallenge, codeChallengeMethod, responseType);
        }
        catch (VneidMockException ex)
        {
            // Never redirect to an unverified redirect_uri: show the error on the provider page instead
            return Content(VneidMockPage.Error(ex.Message), "text/html; charset=utf-8");
        }

        var citizens = VneidMockProvider.Citizens.Select(c => new
        {
            c.IdNumber, c.Password, c.FullName, c.PhoneNumber, HasEmail = c.Email != null
        });
        return Content(VneidMockPage.Render(sessionId, JsonSerializer.Serialize(citizens, JsonSerializerOptions.Web)), "text/html; charset=utf-8");
    }

    [HttpPost("password")]
    public IActionResult Password([FromBody] PasswordRequest request) =>
        Run(() => _provider.SubmitPassword(request.SessionId, request.IdNumber, request.Password));

    [HttpPost("resend")]
    public IActionResult Resend([FromBody] ResendRequest request) =>
        Run(() => _provider.ResendOtp(request.SessionId, request.ViaSms));

    [HttpPost("verify")]
    public IActionResult Verify([FromBody] OtpRequest request) =>
        Run(() => new { redirectUrl = _provider.VerifyOtp(request.SessionId, request.Otp) });

    [HttpPost("qr")]
    public IActionResult Qr([FromBody] QrRequest request) =>
        Run(() => new { redirectUrl = _provider.ScanQr(request.SessionId, request.CitizenIndex) });

    [HttpPost("cancel")]
    public IActionResult Cancel([FromBody] SessionRequest request) =>
        Run(() => new { redirectUrl = _provider.CancelUrl(request.SessionId) });

    [HttpPost("token")]
    [Consumes("application/x-www-form-urlencoded")]
    public IActionResult Token([FromForm] IFormCollection form)
    {
        if (!Enabled) return NotFound();

        var idToken = _provider.ExchangeCode(
            form["grant_type"], form["code"], form["redirect_uri"], form["client_id"], form["client_secret"], form["code_verifier"]);

        return idToken == null
            ? BadRequest(new { error = "invalid_grant" })
            : Ok(new { id_token = idToken, token_type = "Bearer", expires_in = 300 });
    }

    private IActionResult Run(Func<object> action)
    {
        if (!Enabled) return NotFound();
        try
        {
            return Ok(action());
        }
        catch (VneidMockException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
