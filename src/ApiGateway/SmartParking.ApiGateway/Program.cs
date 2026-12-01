using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using SmartParking.ApiGateway;
using SmartParking.Shared.Contracts.Responses;
using SmartParking.Shared.Infrastructure.Configuration;

// Load local environment variables from .env if present
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
});
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(
    options => options.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(
    options => options.Level = System.IO.Compression.CompressionLevel.Fastest);

var gatewayJsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
};

// =============================================
// YARP Reverse Proxy (API Gateway)
// Routes all external REST calls to microservices
// =============================================
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

// =============================================
// Rate Limiter (Protection against DDoS & Brute-force)
// =============================================
builder.Services.AddRateLimiter(options =>
{
    // The team uses only 400/401/403/404/500 for errors: a rate limit is a 400 told apart by errorCode, with a JSON body
    options.RejectionStatusCode = StatusCodes.Status400BadRequest;

    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
        context.HttpContext.Response.ContentType = "application/json";
        var payload = ApiErrorResponse.Fail("Thao tác quá nhanh. Vui lòng thử lại sau ít phút.", "RATE_LIMITED");
        await context.HttpContext.Response.WriteAsync(JsonSerializer.Serialize(payload, gatewayJsonOptions), token);
    };

    // Strict policy for authentication endpoints: 10 requests / 1 minute per IP
    options.AddPolicy("AuthPolicy", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });

    // General policy for other endpoints: 200 requests / 1 minute per signed-in user, or per IP for guests.
    // Per user because the AI assistant calls the Backend through this Gateway from one address for every user:
    // keyed by IP, all Navi users shared one 100/min budget (prompt-injection test 26/11/2026: ~24 of 58 chats hit RATE_LIMITED).
    options.AddPolicy("GeneralPolicy", httpContext =>
    {
        var key = RateLimitPartitionKeys.ForGeneralPolicy(httpContext);
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 200,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});

// =============================================
// JWT Authentication (validate token at gateway)
// =============================================
var jwtSecret = builder.Configuration["JwtSettings:Secret"];
if (string.IsNullOrWhiteSpace(jwtSecret) || System.Text.Encoding.UTF8.GetByteCount(jwtSecret) < 32)
{
    throw new InvalidOperationException("JwtSettings:Secret must be configured with a minimum of 32 bytes (JWT_SECRET in .env).");
}

var jwtIssuer = builder.Configuration["JwtSettings:Issuer"] ?? "SmartParking.Identity";
var jwtAudience = builder.Configuration["JwtSettings:Audience"] ?? "SmartParking.Clients";

builder.Services.AddAuthentication("Bearer")
    .AddJwtBearer("Bearer", options =>
    {
        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                System.Text.Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.Zero
        };

        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                var payload = ApiErrorResponse.Fail("Chưa xác thực quyền truy cập.", "UNAUTHORIZED");
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload, gatewayJsonOptions));
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                var payload = ApiErrorResponse.Fail("Không có quyền truy cập tài nguyên này.", "FORBIDDEN");
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload, gatewayJsonOptions));
            }
        };
    });

builder.Services.AddAuthorization();

// =============================================
// CORS (Whitelisted frontend origins)
// =============================================
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:5173", "http://localhost:3000", "http://localhost:5174" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("DefaultCors", policy =>
    {
        if (builder.Environment.IsDevelopment())
        {
            policy.SetIsOriginAllowed(_ => true)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
    });
});

builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor |
                               Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    // The gateway is the public edge: trusting X-Forwarded-For from any client let callers pick their own
    // rate-limit partition. Only proxies listed in config (e.g. a cloud load balancer) are trusted; none = loopback only.
    foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
        options.KnownProxies.Add(System.Net.IPAddress.Parse(proxy));
    foreach (var network in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseCors("DefaultCors");
app.UseResponseCompression();
// Authentication first (GeneralPolicy partitions by the signed-in user), the limiter before Authorization so a flood of
// 401s on protected routes is limited too
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

// Map YARP proxy - routes defined in appsettings.json
app.MapReverseProxy();

app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "ApiGateway" }));

await app.RunAsync();
