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

    /// <summary>
    /// Creates the mock VNeID controller.
    /// </summary>
    /// <param name="provider">In-memory fake VNeID provider.</param>
    /// <param name="settings">VNeID settings; the mock runs only when Mode is Mock.</param>
    /// <param name="environment">Host environment; the mock runs only in Development.</param>
    public VneidMockController(VneidMockProvider provider, IOptions<VneidSettings> settings, IWebHostEnvironment environment)
    {
        _provider = provider;
        _settings = settings.Value;
        _environment = environment;
    }

    private bool Enabled => _environment.IsDevelopment() && _settings.IsMock && _settings.IsEnabled;

    /// <summary>
    /// Serves the OpenID Connect discovery document of the fake provider.
    /// </summary>
    /// <returns>The discovery document, or 404 when the mock is disabled.</returns>
    [HttpGet(".well-known/openid-configuration")]
    public IActionResult Discovery() => Enabled ? Ok(_provider.Discovery()) : NotFound();

    /// <summary>
    /// Serves the public signing key of the fake provider as a JSON Web Key Set.
    /// </summary>
    /// <returns>The JWKS JSON, or 404 when the mock is disabled.</returns>
    [HttpGet("jwks")]
    public IActionResult Jwks() => Enabled ? Content(_provider.JwksJson(), "application/json") : NotFound();

    /// <summary>
    /// Starts a fake VNeID login (OpenID Connect authorization endpoint) and renders the login page.
    /// </summary>
    /// <param name="responseType">OAuth response_type; must be "code".</param>
    /// <param name="clientId">Registered client ID of SPACEIN.</param>
    /// <param name="redirectUri">Callback URL; must be registered in VneidSettings.</param>
    /// <param name="state">Opaque value echoed back to the callback (CSRF protection).</param>
    /// <param name="nonce">Value copied into the ID token to bind it to the browser session.</param>
    /// <param name="codeChallenge">PKCE S256 challenge.</param>
    /// <param name="codeChallengeMethod">PKCE method; must be "S256".</param>
    /// <returns>The HTML login page, an HTML error page for an invalid request, or 404 when the mock is disabled.</returns>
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
            c.IdNumber, c.Password, c.FullName, c.Gender, BirthYear = c.Birthdate[..4]
        });
        return Content(VneidMockPage.Render(sessionId, JsonSerializer.Serialize(citizens, JsonSerializerOptions.Web)), "text/html; charset=utf-8");
    }

    /// <summary>
    /// Checks a test citizen ID number and password, then sends a 6-digit code to the simulated VNeID app.
    /// </summary>
    /// <param name="request">Session ID, citizen ID number and password.</param>
    /// <returns>The code shown in the simulated app, 400 with a message when the check fails, or 404 when the mock is disabled.</returns>
    [HttpPost("password")]
    public IActionResult Password([FromBody] PasswordRequest request) =>
        Run(() => _provider.SubmitPassword(request.SessionId, request.IdNumber, request.Password));

    /// <summary>
    /// Sends a new 6-digit code through the simulated app or SMS.
    /// </summary>
    /// <param name="request">Session ID and whether to send by SMS.</param>
    /// <returns>The new code, 400 while the resend wait is running, or 404 when the mock is disabled.</returns>
    [HttpPost("resend")]
    public IActionResult Resend([FromBody] ResendRequest request) =>
        Run(() => _provider.ResendOtp(request.SessionId, request.ViaSms));

    /// <summary>
    /// Verifies the 6-digit code and issues an authorization code.
    /// </summary>
    /// <param name="request">Session ID and the code typed by the user.</param>
    /// <returns>The callback URL carrying the authorization code, 400 for a wrong or expired code, or 404 when the mock is disabled.</returns>
    [HttpPost("verify")]
    public IActionResult Verify([FromBody] OtpRequest request) =>
        Run(() => new { redirectUrl = _provider.VerifyOtp(request.SessionId, request.Otp) });

    /// <summary>
    /// Simulates a QR scan with the VNeID app of a test citizen and issues an authorization code.
    /// </summary>
    /// <param name="request">Session ID and the index of the test citizen.</param>
    /// <returns>The callback URL carrying the authorization code, 400 for an unknown citizen or expired session, or 404 when the mock is disabled.</returns>
    [HttpPost("qr")]
    public IActionResult Qr([FromBody] QrRequest request) =>
        Run(() => new { redirectUrl = _provider.ScanQr(request.SessionId, request.CitizenIndex) });

    /// <summary>
    /// Cancels the login and sends the user back to SPACEIN with error=access_denied.
    /// </summary>
    /// <param name="request">Session ID to cancel.</param>
    /// <returns>The callback URL carrying the error, 400 for an expired session, or 404 when the mock is disabled.</returns>
    [HttpPost("cancel")]
    public IActionResult Cancel([FromBody] SessionRequest request) =>
        Run(() => new { redirectUrl = _provider.CancelUrl(request.SessionId) });

    /// <summary>
    /// OpenID Connect token endpoint: exchanges an authorization code and PKCE verifier for a signed ID token.
    /// </summary>
    /// <param name="form">Form fields grant_type, code, redirect_uri, client_id, client_secret and code_verifier.</param>
    /// <returns>The ID token, 400 invalid_grant for any invalid grant, or 404 when the mock is disabled.</returns>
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

    /// <summary>
    /// Runs a provider step and maps provider errors to 400.
    /// </summary>
    /// <param name="action">The provider step to run.</param>
    /// <returns>The step result, 400 with the error message, or 404 when the mock is disabled.</returns>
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
