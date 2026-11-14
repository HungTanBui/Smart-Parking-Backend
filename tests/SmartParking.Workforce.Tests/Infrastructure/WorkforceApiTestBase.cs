using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>A lot as the Workforce tests need it (the lot itself lives in the fake Parking gateway).</summary>
/// <param name="Id">The lot id.</param>
/// <param name="Code">The lot code.</param>
/// <param name="Name">The lot name.</param>
/// <param name="Latitude">Lot latitude.</param>
/// <param name="Longitude">Lot longitude.</param>
/// <param name="EntranceLatitude">Entrance latitude.</param>
/// <param name="EntranceLongitude">Entrance longitude.</param>
/// <param name="ManagerId">The owning manager.</param>
public record ParkingLotData(
    Guid Id,
    string Code,
    string Name,
    decimal Latitude,
    decimal Longitude,
    decimal? EntranceLatitude,
    decimal? EntranceLongitude,
    Guid? ManagerId);

/// <summary>A paged API result.</summary>
/// <typeparam name="T">Item type.</typeparam>
/// <param name="Items">The items.</param>
/// <param name="Page">Page number.</param>
/// <param name="PageSize">Page size.</param>
/// <param name="TotalCount">Total items.</param>
/// <param name="TotalPages">Total pages.</param>
public record PagedData<T>(List<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);

/// <summary>A parsed API response.</summary>
/// <typeparam name="T">Data type.</typeparam>
/// <param name="Status">HTTP status.</param>
/// <param name="Success">The success flag.</param>
/// <param name="Message">The message.</param>
/// <param name="ErrorCode">The error code.</param>
/// <param name="Data">The data.</param>
/// <param name="Errors">Field errors.</param>
/// <param name="Body">The raw body.</param>
/// <param name="Raw">The raw response.</param>
public record ApiResult<T>(
    HttpStatusCode Status,
    bool Success,
    string? Message,
    string? ErrorCode,
    T? Data,
    Dictionary<string, string[]>? Errors,
    string Body,
    HttpResponseMessage Raw);

/// <summary>A signed-in test user.</summary>
public class TestUser
{
    /// <summary>The user id.</summary>
    public Guid UserId { get; init; }

    /// <summary>The role.</summary>
    public string Role { get; init; } = "User";

    /// <summary>The access token.</summary>
    public string Token { get; set; } = string.Empty;
}

/// <summary>
/// Base class of the Workforce API tests: users, HTTP helpers and lots (lots are created in the fake Parking gateway).
/// </summary>
public abstract class WorkforceApiTestBase
{
    /// <summary>Manager lot routes.</summary>
    protected const string ManagerBase = "/api/v1/manager/parking-lots";

    /// <summary>JSON options for reading responses.</summary>
    protected static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The API host.</summary>
    protected readonly WorkforceApiFactory Factory;

    /// <summary>HTTP client of the API host.</summary>
    protected readonly HttpClient Client;

    /// <summary>
    /// Creates the test base.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    protected WorkforceApiTestBase(WorkforceApiFactory factory)
    {
        Factory = factory;
        Client = factory.CreateClient();
    }

    /// <summary>
    /// Signs in a new user.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <returns>The user with a valid token.</returns>
    protected TestUser NewUser(string role = "User")
    {
        var userId = Guid.NewGuid();
        var sessionId = Factory.Sessions.StartSession(userId);
        return new TestUser { UserId = userId, Role = role, Token = Factory.CreateToken(userId, sessionId, role) };
    }

    /// <summary>Signs in a new admin.</summary>
    /// <returns>The admin.</returns>
    protected TestUser NewAdmin() => NewUser("Admin");

    /// <summary>Signs in a new manager.</summary>
    /// <returns>The manager.</returns>
    protected TestUser NewManager() => NewUser("Manager");

    /// <summary>
    /// Logs the user in again elsewhere: the previous token's session is replaced.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The new token.</returns>
    protected string LoginAgain(TestUser user)
    {
        var sessionId = Factory.Sessions.StartSession(user.UserId);
        user.Token = Factory.CreateToken(user.UserId, sessionId, user.Role);
        return user.Token;
    }

    /// <summary>Unique short token to avoid clashes between tests.</summary>
    /// <returns>Ten hex characters.</returns>
    protected static string Tag() => Guid.NewGuid().ToString("N")[..10];

    /// <summary>
    /// Sends a GET.
    /// </summary>
    /// <typeparam name="T">Data type.</typeparam>
    /// <param name="url">The URL.</param>
    /// <param name="user">The caller; anonymous when null.</param>
    /// <returns>The parsed response.</returns>
    protected Task<ApiResult<T>> GetAsync<T>(string url, TestUser? user = null) =>
        SendAsync<T>(HttpMethod.Get, url, null, user?.Token);

    /// <summary>
    /// Sends a POST with a JSON body.
    /// </summary>
    /// <typeparam name="T">Data type.</typeparam>
    /// <param name="url">The URL.</param>
    /// <param name="body">The body; none when null.</param>
    /// <param name="user">The caller.</param>
    /// <returns>The parsed response.</returns>
    protected Task<ApiResult<T>> PostAsync<T>(string url, object? body, TestUser? user) =>
        SendAsync<T>(HttpMethod.Post, url, body == null ? null : JsonContent.Create(body), user?.Token);

    /// <summary>
    /// Sends a PUT with a JSON body.
    /// </summary>
    /// <typeparam name="T">Data type.</typeparam>
    /// <param name="url">The URL.</param>
    /// <param name="body">The body.</param>
    /// <param name="user">The caller.</param>
    /// <returns>The parsed response.</returns>
    protected Task<ApiResult<T>> PutAsync<T>(string url, object body, TestUser? user) =>
        SendAsync<T>(HttpMethod.Put, url, JsonContent.Create(body), user?.Token);

    /// <summary>
    /// Sends a PATCH with a JSON body.
    /// </summary>
    /// <typeparam name="T">Data type.</typeparam>
    /// <param name="url">The URL.</param>
    /// <param name="body">The body.</param>
    /// <param name="user">The caller.</param>
    /// <returns>The parsed response.</returns>
    protected Task<ApiResult<T>> PatchAsync<T>(string url, object body, TestUser? user) =>
        SendAsync<T>(HttpMethod.Patch, url, JsonContent.Create(body), user?.Token);

    /// <summary>
    /// Sends a DELETE.
    /// </summary>
    /// <typeparam name="T">Data type.</typeparam>
    /// <param name="url">The URL.</param>
    /// <param name="user">The caller.</param>
    /// <returns>The parsed response.</returns>
    protected Task<ApiResult<T>> DeleteAsync<T>(string url, TestUser? user) =>
        SendAsync<T>(HttpMethod.Delete, url, null, user?.Token);

    /// <summary>
    /// Sends a request with an explicit token.
    /// </summary>
    /// <typeparam name="T">Data type.</typeparam>
    /// <param name="method">HTTP method.</param>
    /// <param name="url">The URL.</param>
    /// <param name="body">The body; none when null.</param>
    /// <param name="token">The access token.</param>
    /// <returns>The parsed response.</returns>
    protected Task<ApiResult<T>> SendWithTokenAsync<T>(HttpMethod method, string url, object? body, string token) =>
        SendAsync<T>(method, url, body == null ? null : JsonContent.Create(body), token);

    /// <summary>
    /// Creates a lot in the fake Parking service. With a manager the lot belongs to that manager; with anyone else it has none.
    /// </summary>
    /// <param name="user">The manager (or another user for a lot without a manager).</param>
    /// <param name="name">Ignored; kept for the old call sites.</param>
    /// <param name="address">Ignored; kept for the old call sites.</param>
    /// <param name="code">The lot code; unique when null.</param>
    /// <returns>The lot.</returns>
    protected Task<ParkingLotData> CreateOkAsync(TestUser user, string? name = null, string? address = null, string? code = null)
    {
        var lot = Factory.Lots.AddLot(user.Role == "Manager" ? user.UserId : null, code);
        return Task.FromResult(new ParkingLotData(lot.Id, lot.Code, lot.Name, lot.Latitude, lot.Longitude,
            lot.EntranceLatitude, lot.EntranceLongitude, lot.ManagerId));
    }

    /// <summary>
    /// Puts a staff member on duty at a lot in the fake Parking service.
    /// </summary>
    /// <param name="staffId">The staff member.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="managerId">Ignored; kept for the old call sites.</param>
    /// <returns>A completed task.</returns>
    protected Task PutStaffOnLotAsync(Guid staffId, Guid lotId, Guid managerId)
    {
        Factory.Lots.PutStaff(staffId, lotId);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Sends a request and parses the team's response envelope.
    /// </summary>
    /// <typeparam name="T">Data type.</typeparam>
    /// <param name="method">HTTP method.</param>
    /// <param name="url">The URL.</param>
    /// <param name="content">The body.</param>
    /// <param name="token">The access token; anonymous when null.</param>
    /// <returns>The parsed response.</returns>
    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, HttpContent? content, string? token)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (token != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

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
}
