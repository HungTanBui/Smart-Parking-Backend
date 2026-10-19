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
// JWT Authentication (validate token at gateway)
// =============================================
var jwtSecret = builder.Configuration["JwtSettings:Secret"] ?? "SuperSecretKeyForSmartParkingSystem_MakeItAtLeast32BytesLong!";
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
// CORS (allow frontend)
// =============================================
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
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
app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();

// Map YARP proxy - routes defined in appsettings.json.
app.MapReverseProxy();

app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "ApiGateway" }));

app.Run();
