using SmartParking.Shared.Contracts.Seed;
﻿using SmartParking.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.API.Extensions;
using SmartParking.Identity.API.Grpc;
using SmartParking.Identity.Application;
using SmartParking.Identity.Infrastructure;
using SmartParking.Identity.Persistence;
using SmartParking.Identity.Persistence.Seed;
using SmartParking.Shared.Infrastructure.Configuration;
using SmartParking.Shared.Infrastructure.Json;

// Load local environment variables from .env if present
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

// =============================================
// 1. Clean Architecture – Infrastructure & Application layers
// =============================================
builder.Services.AddPersistenceServices(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();

// =============================================
// 2. gRPC Server (service-to-service)
// =============================================
builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.Interceptors.Add<InternalPortInterceptor>();
});

// =============================================
// 4. REST API & Swagger UI
// =============================================
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.AddUtcIsoDateTimeConverters())
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errorsDict = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

            foreach (var (key, value) in context.ModelState)
            {
                if (value.Errors.Count > 0)
                {
                    var camelKey = SmartParking.Identity.API.Middlewares.ErrorExceptionHandler.ToCamelCase(key);
                    var errorMsgs = value.Errors
                        .Select(_ => SmartParking.Identity.Application.Common.Constants.CommonMessages.InvalidInputValue)
                        .ToArray();
                    errorsDict[camelKey] = errorMsgs;
                }
            }

            var response = new SmartParking.Identity.Application.Common.Models.Exceptions.ErrorMessage
            {
                Success = false,
                Message = SmartParking.Identity.Application.Common.Constants.CommonMessages.ValidationFailed,
                ErrorCode = SmartParking.Identity.Application.Common.Constants.ErrorCodes.ValidationFailed,
                Errors = errorsDict
            };

            return new BadRequestObjectResult(response);
        };
    });
builder.Services.AddTransient<SmartParking.Identity.API.Middlewares.ExceptionHandlingMiddleware>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "SmartParking Identity API",
        Version = "v1"
    });
    c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Example: \"Bearer {token}\"",
        Name = "Authorization",
        In = Microsoft.OpenApi.ParameterLocation.Header,
        Type = Microsoft.OpenApi.SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });
    c.AddSecurityRequirement(_ => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer"),
            new List<string>()
        }
    });
});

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

// =============================================
// 5. Authentication & Authorization (JWT)
// =============================================
var jwtSettings = builder.Configuration.GetSection(SmartParking.Identity.Infrastructure.Authentication.JwtSettings.SectionName)
    .Get<SmartParking.Identity.Infrastructure.Authentication.JwtSettings>();

if (jwtSettings != null && !string.IsNullOrEmpty(jwtSettings.Secret))
{
    builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtSettings.Issuer,
                ValidAudience = jwtSettings.Audience,
                IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                    System.Text.Encoding.UTF8.GetBytes(jwtSettings.Secret)),
                ClockSkew = TimeSpan.Zero
            };

            options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var userSessionService = context.HttpContext.RequestServices.GetRequiredService<SmartParking.Identity.Application.Interfaces.Auth.IUserSessionService>();
                    var userIdClaim = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                                   ?? context.Principal?.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
                    var sessionIdClaim = context.Principal?.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sid)?.Value
                                      ?? context.Principal?.FindFirst("sessionId")?.Value;

                    if (string.IsNullOrEmpty(userIdClaim) || string.IsNullOrEmpty(sessionIdClaim))
                    {
                        context.Fail("INVALID_TOKEN_CLAIMS");
                        return;
                    }

                    if (!Guid.TryParse(userIdClaim, out var userId) || !Guid.TryParse(sessionIdClaim, out var sessionId))
                    {
                        context.Fail("INVALID_TOKEN_CLAIMS_FORMAT");
                        return;
                    }

                    var isValid = await userSessionService.ValidateSessionAsync(userId, sessionId, context.HttpContext.RequestAborted);
                    if (!isValid)
                    {
                        context.Fail("SESSION_TERMINATED");
                    }
                },
                OnChallenge = async context =>
                {
                    context.HandleResponse();
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.ContentType = "application/json";

                    var isSessionTerminated = context.AuthenticateFailure?.Message == "SESSION_TERMINATED";
                    var errorCode = isSessionTerminated
                        ? SmartParking.Identity.Application.Common.Constants.ErrorCodes.SessionTerminated
                        : SmartParking.Identity.Application.Common.Constants.ErrorCodes.Unauthorized;
                    var message = isSessionTerminated
                        ? SmartParking.Identity.Application.Common.Constants.AuthMessages.SessionTerminated
                        : SmartParking.Identity.Application.Common.Constants.AuthMessages.UnauthorizedAccess;

                    var responsePayload = new
                    {
                        success = false,
                        message = message,
                        errorCode = errorCode,
                        errorDetails = new[]
                        {
                            new { errorCode = errorCode, errorMessage = message, errorField = (string?)null }
                        },
                        errors = (object?)null
                    };
                    await context.Response.WriteAsync(
                        System.Text.Json.JsonSerializer.Serialize(responsePayload, new System.Text.Json.JsonSerializerOptions
                        {
                            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
                        }), context.HttpContext.RequestAborted);
                },
                OnForbidden = async context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/json";

                    var errorCode = SmartParking.Identity.Application.Common.Constants.ErrorCodes.Forbidden;
                    var message = SmartParking.Identity.Application.Common.Constants.AuthMessages.ForbiddenAccess;

                    var responsePayload = new
                    {
                        success = false,
                        message = message,
                        errorCode = errorCode,
                        errorDetails = new[]
                        {
                            new { errorCode = errorCode, errorMessage = message, errorField = (string?)null }
                        },
                        errors = (object?)null
                    };
                    await context.Response.WriteAsync(
                        System.Text.Json.JsonSerializer.Serialize(responsePayload, new System.Text.Json.JsonSerializerOptions
                        {
                            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
                        }), context.HttpContext.RequestAborted);
                }
            };
        });
}

builder.Services.AddAuthorization();
builder.Services.AddVneidRateLimit();

// =============================================
// Build & Configure Pipeline
// =============================================
var app = builder.Build();

// Auto-migrate & Seed Roles on startup
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    var configuration = services.GetRequiredService<IConfiguration>();
    try
    {
        var dbContext = services.GetRequiredService<IdentityDbContext>();
        var passwordHasher = services.GetRequiredService<SmartParking.Identity.Application.Interfaces.Auth.IPasswordHasher>();
        await dbContext.Database.MigrateAsync();
        await IdentityDataSeeder.SeedAsync(dbContext, configuration, passwordHasher);
        if (DemoAccounts.IsEnabled(configuration[DemoAccounts.EnabledKey]))
        {
            var demoPassword = DemoAccounts.ResolvePassword(configuration[DemoAccounts.PasswordKey]);
            if (demoPassword is null)
            {
                // No built-in fallback: a password written in the code would be public
                logger.LogWarning("DEMO_DATA_ENABLED is true but DEMO_DATA_PASSWORD is empty; demo accounts were not seeded.");
            }
            else
            {
                var added = await DemoAccountSeeder.SeedAsync(dbContext, demoPassword, passwordHasher);
                logger.LogInformation("Demo accounts seeded: {Count} new.", added);
            }
        }
        logger.LogInformation("Database migrated, roles and default admin seeded successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while migrating or seeding the database.");
    }
}

// Forwarded headers from reverse proxies (YARP / Gateway / Nginx)
app.UseForwardedHeaders();

// Global exception handling
app.UseExceptionHandler("/Error");
app.UseMiddleware<SmartParking.Identity.API.Middlewares.ExceptionHandlingMiddleware>();

// Swagger UI in Development
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "SmartParking Identity API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseHttpsRedirection();
app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Map REST Controllers
app.MapControllers();

// Map gRPC services
app.MapGrpcService<IdentityGrpcService>();

// Health check endpoint
app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "Identity" }));

await app.RunAsync();
