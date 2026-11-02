using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using SmartParking.Shared.Infrastructure.Configuration;
using Yarp.ReverseProxy.Configuration;

// Load local environment variables from .env if present
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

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
    options.OnRejected = (context, cancellationToken) => new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(
        new { success = false, message = "Thao tác quá nhanh. Vui lòng thử lại sau ít phút.", errorCode = "RATE_LIMITED" },
        cancellationToken));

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

    // General policy for other endpoints: 100 requests / 1 minute per IP
    options.AddPolicy("GeneralPolicy", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 100,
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
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseCors("DefaultCors");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Map YARP proxy - routes defined in appsettings.json
app.MapReverseProxy();

app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "ApiGateway" }));

await app.RunAsync();
