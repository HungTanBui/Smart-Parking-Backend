using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SmartParking.Vehicle.Tests.Infrastructure;

public record VehicleData(
    Guid Id,
    string VehicleCode,
    string LicensePlate,
    string? NormalizedLicensePlate,
    string VehicleType,
    string EngineType,
    string? VehicleBrand,
    string? VehicleModel,
    string? CustomName,
    string? VehicleColor,
    bool AutoPayment,
    bool HasImage,
    string? ImageUrl,
    string AccessRole,
    DateTime? CreatedAt,
    DateTime? UpdatedAt);

public record ApiResult<T>(
    HttpStatusCode Status,
    bool Success,
    string? Message,
    string? ErrorCode,
    T? Data,
    Dictionary<string, string[]>? Errors,
    HttpResponseMessage Raw);

/// <summary>A signed-in test user with a current session.</summary>
public class TestUser
{
    public Guid UserId { get; init; }
    public string Token { get; set; } = string.Empty;
}

/// <summary>Helpers bound to the REST routes under /api/vehicles.</summary>
public abstract class VehicleApiTestBase
{
    protected const string Base = "/api/v1/vehicles";
    protected const string LegacyBase = "/api/vehicles";
    protected const string ListUrl = Base;
    protected const string AddUrl = Base;
    protected const string OcrUrl = Base + "/certificate/ocr";
    protected static string ItemUrl(Guid id) => $"{Base}/{id}";
    protected static string ImageUrl(Guid id) => $"{Base}/{id}/image";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    protected readonly VehicleApiFactory Factory;
    protected readonly HttpClient Client;

    protected VehicleApiTestBase(VehicleApiFactory factory)
    {
        Factory = factory;
        Client = factory.CreateClient();
    }

    // ── Users & sessions ────────────────────────────────────────────────

    protected TestUser NewUser()
    {
        var userId = Guid.NewGuid();
        var sessionId = Factory.Sessions.StartSession(userId);
        return new TestUser { UserId = userId, Token = Factory.CreateToken(userId, sessionId) };
    }

    /// <summary>Logs the user in again (e.g. on another device): the previous token's session is replaced.</summary>
    protected string LoginAgain(TestUser user)
    {
        var sessionId = Factory.Sessions.StartSession(user.UserId);
        user.Token = Factory.CreateToken(user.UserId, sessionId);
        return user.Token;
    }

    /// <summary>Random valid car plate, e.g. "51K-123.45" (province 11-99, 5 digits).</summary>
    protected static string NewPlate()
    {
        var province = Random.Shared.Next(11, 100);
        var series = (char)('A' + Random.Shared.Next(0, 26));
        var digits = Random.Shared.Next(0, 100000).ToString("D5");
        return $"{province}{series}-{digits[..3]}.{digits[3..]}";
    }

    protected static string Normalized(string plate) =>
        plate.Replace("-", "").Replace(".", "").Replace(" ", "").ToUpperInvariant();

    // ── HTTP helpers ────────────────────────────────────────────────────

    protected Task<ApiResult<T>> GetAsync<T>(string url, TestUser? user) => SendAsync<T>(HttpMethod.Get, url, null, user?.Token);

    protected Task<ApiResult<T>> GetWithTokenAsync<T>(string url, string token) => SendAsync<T>(HttpMethod.Get, url, null, token);

    protected Task<ApiResult<T>> PostAsync<T>(string url, object? body, TestUser? user) =>
        SendAsync<T>(HttpMethod.Post, url, body == null ? null : JsonContent.Create(body), user?.Token);

    protected Task<ApiResult<T>> PutAsync<T>(string url, object body, TestUser? user) =>
        SendAsync<T>(HttpMethod.Put, url, JsonContent.Create(body), user?.Token);

    protected Task<ApiResult<T>> DeleteAsync<T>(string url, TestUser? user) =>
        SendAsync<T>(HttpMethod.Delete, url, null, user?.Token);

    protected Task<ApiResult<VehicleData>> UploadImageAsync(Guid vehicleId, byte[] content, string fileName, string contentType, TestUser user) =>
        SendAsync<VehicleData>(HttpMethod.Put, ImageUrl(vehicleId), FileForm(content, fileName, contentType), user.Token);

    protected Task<ApiResult<T>> PostFileAsync<T>(string url, byte[] content, string fileName, string contentType, TestUser user) =>
        SendAsync<T>(HttpMethod.Post, url, FileForm(content, fileName, contentType), user.Token);

    private static MultipartFormDataContent FileForm(byte[] content, string fileName, string contentType)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return form;
    }

    protected async Task<HttpResponseMessage> GetImageAsync(Guid vehicleId, TestUser user)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ImageUrl(vehicleId));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.Token);
        return await Client.SendAsync(request);
    }

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, HttpContent? content, string? token)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await Client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();

        if (string.IsNullOrWhiteSpace(text) || !text.TrimStart().StartsWith('{'))
        {
            return new ApiResult<T>(response.StatusCode, false, null, null, default, null, response);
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

        return new ApiResult<T>(response.StatusCode, success, Str("message"), Str("errorCode"), data, errors, response);
    }

    // ── Vehicle flows ───────────────────────────────────────────────────

    protected Task<ApiResult<VehicleData>> AddVehicleAsync(TestUser user, string plate, string? engineType = "ev",
        string? brand = "VinFast", string? model = "VF 8", string? customName = "Xe gia đình", string? color = "Trắng") =>
        PostAsync<VehicleData>(AddUrl, new
        {
            licensePlate = plate,
            engineType,
            vehicleBrand = brand,
            vehicleModel = model,
            customName,
            vehicleColor = color
        }, user);

    protected async Task<VehicleData> AddVehicleOkAsync(TestUser user, string? plate = null)
    {
        var result = await AddVehicleAsync(user, plate ?? NewPlate());
        Assert.Equal(HttpStatusCode.Created, result.Status);
        return result.Data!;
    }

    protected Task<ApiResult<List<VehicleData>>> ListAsync(TestUser user) => GetAsync<List<VehicleData>>(ListUrl, user);

    /// <summary>PUT /api/vehicles/{id} (full update).</summary>
    protected Task<ApiResult<VehicleData>> UpdateAsync(Guid id, object body, TestUser user) => PutAsync<VehicleData>(ItemUrl(id), body, user);

    /// <summary>Full update keeping the current plate and changing only the given fields.</summary>
    protected Task<ApiResult<VehicleData>> UpdateKeepingPlateAsync(VehicleData vehicle, TestUser user,
        string? customName = null, string? color = null, string? engineType = null) =>
        UpdateAsync(vehicle.Id, new
        {
            licensePlate = vehicle.LicensePlate,
            vehicleType = "Car",
            engineType = engineType ?? vehicle.EngineType,
            vehicleBrand = vehicle.VehicleBrand,
            vehicleModel = vehicle.VehicleModel,
            customName = customName ?? vehicle.CustomName,
            vehicleColor = color ?? vehicle.VehicleColor
        }, user);

    protected Task<ApiResult<object>> RemoveAsync(Guid id, TestUser user) => DeleteAsync<object>(ItemUrl(id), user);

    // ── Test images ─────────────────────────────────────────────────────

    protected static byte[] JpegBytes(int size = 2048)
    {
        var bytes = new byte[size];
        Random.Shared.NextBytes(bytes);
        bytes[0] = 0xFF; bytes[1] = 0xD8; bytes[2] = 0xFF; bytes[3] = 0xE0;
        return bytes;
    }

    protected static byte[] PngBytes(int size = 2048)
    {
        var bytes = new byte[size];
        Random.Shared.NextBytes(bytes);
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        return bytes;
    }
}
