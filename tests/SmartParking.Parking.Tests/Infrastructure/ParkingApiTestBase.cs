using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SmartParking.Parking.Tests.Infrastructure;

public record SlotStatsData(int Total, int Available, int Reserved, int Occupied, int Maintenance, double OccupancyRate);

public record ParkingLotData(
    Guid Id,
    string Code,
    string Name,
    string Address,
    string? Description,
    decimal Latitude,
    decimal Longitude,
    decimal? EntranceLatitude,
    decimal? EntranceLongitude,
    string Status,
    string? StatusReason,
    bool IsActive,
    bool Is24Hours,
    string? OpenTime,
    string? CloseTime,
    string? ContactPhone,
    decimal? HeightLimitMeters,
    bool IsCovered,
    List<string> Amenities,
    int SearchRadiusMeters,
    List<string> SupportedVehicleTypes,
    int TotalFloors,
    SlotStatsData Slots,
    DateTime CreatedAt,
    Guid? CreatedBy,
    DateTime? UpdatedAt,
    Guid? UpdatedBy,
    decimal? HourlyPrice = null,
    double? DistanceMeters = null,
    string? DistanceText = null,
    bool HasEvCharging = false,
    Guid? ManagerId = null);

public record PagedData<T>(List<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);

public record ApiResult<T>(
    HttpStatusCode Status,
    bool Success,
    string? Message,
    string? ErrorCode,
    T? Data,
    Dictionary<string, string[]>? Errors,
    string Body,
    HttpResponseMessage Raw);

/// <summary>A signed-in test user with a current session.</summary>
public class TestUser
{
    public Guid UserId { get; init; }
    public string Role { get; init; } = "User";
    public string Token { get; set; } = string.Empty;
}

/// <summary>
/// Helpers for the parking lot API: public reads under /api/v1/parking-lots, admin actions under
/// /api/v1/admin/parking-lots, lot owner (manager) actions under /api/v1/manager/parking-lots.
/// </summary>
public abstract class ParkingApiTestBase
{
    /// <summary>Public (anonymous) reads.</summary>
    protected const string Base = "/api/v1/parking-lots";
    protected const string AdminBase = "/api/v1/admin/parking-lots";
    protected const string ManagerBase = "/api/v1/manager/parking-lots";

    protected static string ItemUrl(Guid id) => $"{Base}/{id}";
    protected static string ManagerItemUrl(Guid id) => $"{ManagerBase}/{id}";
    protected static string StatusUrl(Guid id) => $"{ManagerBase}/{id}/status";
    protected static string DeactivateUrl(Guid id) => $"{AdminBase}/{id}/deactivate";
    protected static string ActivateUrl(Guid id) => $"{AdminBase}/{id}/activate";
    protected static string AssignManagerUrl(Guid id) => $"{AdminBase}/{id}/manager";

    protected static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    protected readonly ParkingApiFactory Factory;
    protected readonly HttpClient Client;

    protected ParkingApiTestBase(ParkingApiFactory factory)
    {
        Factory = factory;
        Client = factory.CreateClient();
    }

    // ── Users & sessions ────────────────────────────────────────────────

    protected TestUser NewUser(string role = "User")
    {
        var userId = Guid.NewGuid();
        var sessionId = Factory.Sessions.StartSession(userId);
        return new TestUser { UserId = userId, Role = role, Token = Factory.CreateToken(userId, sessionId, role) };
    }

    protected TestUser NewAdmin() => NewUser("Admin");

    protected TestUser NewManager() => NewUser("Manager");

    /// <summary>Logs the user in again elsewhere: the previous token's session is replaced.</summary>
    protected string LoginAgain(TestUser user)
    {
        var sessionId = Factory.Sessions.StartSession(user.UserId);
        user.Token = Factory.CreateToken(user.UserId, sessionId, user.Role);
        return user.Token;
    }

    // ── Request bodies ──────────────────────────────────────────────────

    /// <summary>Unique token to make names searchable and avoid clashes between tests.</summary>
    protected static string Tag() => Guid.NewGuid().ToString("N")[..10];

    protected static Dictionary<string, object?> LotBody(string name, string? address = null, string? code = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["address"] = address ?? $"{Random.Shared.Next(1, 999)} Lê Lợi, Quận 1, TP. Hồ Chí Minh",
            ["description"] = "Bãi đỗ thử nghiệm",
            ["latitude"] = 10.772123m,
            ["longitude"] = 106.698765m,
            ["entranceLatitude"] = 10.772200m,
            ["entranceLongitude"] = 106.698800m,
            ["is24Hours"] = false,
            ["openTime"] = "06:00",
            ["closeTime"] = "22:30",
            ["contactPhone"] = "0901 234 567",
            ["heightLimitMeters"] = 2.2m,
            ["isCovered"] = true,
            ["amenities"] = new[] { "EvCharging", "camera" },
            ["searchRadiusMeters"] = 1500,
            ["supportedVehicleTypes"] = new[] { "Car" }
        };

        if (code != null) body["code"] = code;
        return body;
    }

    protected static Dictionary<string, object?> With(Dictionary<string, object?> body, string key, object? value)
    {
        var copy = new Dictionary<string, object?>(body) { [key] = value };
        return copy;
    }

    // ── HTTP helpers ────────────────────────────────────────────────────

    /// <summary>
    /// GET. An anonymous read of a lot-owner URL (/api/v1/manager/parking-lots/...) goes to the same public resource
    /// (/api/v1/parking-lots/...), so tests can build one URL and read it as the manager or as the public.
    /// </summary>
    protected Task<ApiResult<T>> GetAsync<T>(string url, TestUser? user = null) =>
        SendAsync<T>(HttpMethod.Get, user == null && url.StartsWith(ManagerBase) ? Base + url[ManagerBase.Length..] : url, null, user?.Token);

    protected Task<ApiResult<T>> PostAsync<T>(string url, object? body, TestUser? user) =>
        SendAsync<T>(HttpMethod.Post, url, body == null ? null : JsonContent.Create(body), user?.Token);

    protected Task<ApiResult<T>> PutAsync<T>(string url, object body, TestUser? user) =>
        SendAsync<T>(HttpMethod.Put, url, JsonContent.Create(body), user?.Token);

    protected Task<ApiResult<T>> PatchAsync<T>(string url, object body, TestUser? user) =>
        SendAsync<T>(HttpMethod.Patch, url, JsonContent.Create(body), user?.Token);

    protected Task<ApiResult<T>> DeleteAsync<T>(string url, TestUser? user) =>
        SendAsync<T>(HttpMethod.Delete, url, null, user?.Token);

    protected Task<ApiResult<T>> SendWithTokenAsync<T>(HttpMethod method, string url, object? body, string token) =>
        SendAsync<T>(method, url, body == null ? null : JsonContent.Create(body), token);

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, HttpContent? content, string? token)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await Client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();

        if (string.IsNullOrWhiteSpace(text) || !text.TrimStart().StartsWith('{'))
        {
            return new ApiResult<T>(response.StatusCode, false, null, null, default, null, text, response);
        }

        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        string? Str(string name) => root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

        var data = root.TryGetProperty("data", out var d) && d.ValueKind is JsonValueKind.Object or JsonValueKind.Array
            ? d.Deserialize<T>(Json)
            : default;
        var errors = root.TryGetProperty("errors", out var e) && e.ValueKind == JsonValueKind.Object
            ? e.Deserialize<Dictionary<string, string[]>>(Json)
            : null;
        var success = root.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;

        return new ApiResult<T>(response.StatusCode, success, Str("message"), Str("errorCode"), data, errors, text, response);
    }

    // ── Lot flows ───────────────────────────────────────────────────────

    /// <summary>POST /api/v1/admin/parking-lots (admins create lots).</summary>
    protected Task<ApiResult<ParkingLotData>> CreateAsync(object body, TestUser? user) => PostAsync<ParkingLotData>(AdminBase, body, user);

    /// <summary>
    /// Creates a lot. With an admin the lot has no manager; with a manager a new admin creates the lot already
    /// assigned to that manager, who can then run it under /api/v1/manager/parking-lots.
    /// </summary>
    protected async Task<ParkingLotData> CreateOkAsync(TestUser user, string? name = null, string? address = null, string? code = null)
    {
        var body = LotBody(name ?? $"Bãi thử {Tag()}", address, code);
        var creator = user;
        if (user.Role == "Manager")
        {
            body["managerId"] = user.UserId;
            creator = NewAdmin();
        }

        var result = await CreateAsync(body, creator);
        Assert.True(result.Status == HttpStatusCode.Created, result.Body);
        return result.Data!;
    }

    protected Task<ApiResult<ParkingLotData>> GetLotAsync(Guid id, TestUser? user = null) => GetAsync<ParkingLotData>(ItemUrl(id), user);

    protected Task<ApiResult<PagedData<ParkingLotData>>> ListAsync(string query = "", TestUser? user = null) =>
        GetAsync<PagedData<ParkingLotData>>(Base + query, user);
}
