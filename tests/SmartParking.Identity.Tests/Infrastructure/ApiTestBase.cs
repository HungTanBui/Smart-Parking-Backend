using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Entities;

namespace SmartParking.Identity.Tests.Infrastructure;

public record UserData(Guid UserId, string Email, string FullName, string Role);

public record LoginData(string AccessToken, string RefreshToken, string TokenType, int ExpiresIn, UserData User);

public record ProfileData(string Email, string FullName, string? PhoneNumber, string RoleName, string? AvatarUrl);

public record ApiResult<T>(HttpStatusCode Status, bool Success, string? Message, string? ErrorCode, T? Data, Dictionary<string, string[]>? Errors);

public abstract class ApiTestBase
{
    public const string DefaultPassword = "Password123!";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    protected readonly IdentityApiFactory Factory;
    protected readonly HttpClient Client;

    protected ApiTestBase(IdentityApiFactory factory)
    {
        Factory = factory;
        Client = factory.CreateClient();
    }

    protected static string NewEmail(string prefix = "t") => $"{prefix}{Guid.NewGuid():N}"[..20] + "@gmail.com";

    protected static string NewSub() => $"google-sub-{Guid.NewGuid():N}";

    protected Task<ApiResult<T>> PostAsync<T>(string url, object body, string? accessToken = null) =>
        SendAsync<T>(HttpMethod.Post, url, body, accessToken);

    protected Task<ApiResult<T>> GetAsync<T>(string url, string? accessToken = null) =>
        SendAsync<T>(HttpMethod.Get, url, null, accessToken);

    protected Task<ApiResult<T>> PatchAsync<T>(string url, object body, string? accessToken = null) =>
        SendAsync<T>(HttpMethod.Patch, url, body, accessToken);

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, object? body, string? accessToken)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body != null) request.Content = JsonContent.Create(body);
        if (accessToken != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await Client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();

        if (string.IsNullOrWhiteSpace(text))
        {
            return new ApiResult<T>(response.StatusCode, false, null, null, default, null);
        }

        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        string? Str(string name) => root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

        var data = root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object
            ? d.Deserialize<T>(Json)
            : default;
        var errors = root.TryGetProperty("errors", out var e) && e.ValueKind == JsonValueKind.Object
            ? e.Deserialize<Dictionary<string, string[]>>(Json)
            : null;
        var success = root.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;

        return new ApiResult<T>(response.StatusCode, success, Str("message"), Str("errorCode"), data, errors);
    }

    // ── Flows ───────────────────────────────────────────────────────────

    protected Task<ApiResult<LoginData>> GoogleLoginAsync(string idToken) =>
        PostAsync<LoginData>("/api/auth/google", new { idToken });

    protected Task<ApiResult<LoginData>> GoogleLoginAsync(GoogleUserInfo info) =>
        GoogleLoginAsync(Factory.Google.Register(info));

    protected Task<ApiResult<LoginData>> PasswordLoginAsync(string email, string password = DefaultPassword) =>
        PostAsync<LoginData>("/api/auth/login", new { email, password });

    protected async Task RegisterAsync(string email, string fullName = "Nguyen Van Test", bool verify = true)
    {
        var register = await PostAsync<object>("/api/auth/register", new
        {
            email,
            fullName,
            password = DefaultPassword,
            confirmPassword = DefaultPassword
        });
        Assert.Equal(HttpStatusCode.Created, register.Status);

        var code = await Factory.Email.WaitForVerificationCodeAsync(email);
        if (verify)
        {
            var verified = await PostAsync<object>("/api/auth/verify-email", new { email, code });
            Assert.Equal(HttpStatusCode.OK, verified.Status);
        }
    }

    protected Task<User?> FindUserByEmailAsync(string email) =>
        Factory.WithDbAsync(db => db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email.ToLowerInvariant()));

    protected Task<User?> FindUserBySubAsync(string sub) =>
        Factory.WithDbAsync(db => db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.GoogleSubject == sub));

    protected Task<int> CountUsersAsync(string email) =>
        Factory.WithDbAsync(db => db.Users.CountAsync(u => u.Email == email.ToLowerInvariant()));
}
