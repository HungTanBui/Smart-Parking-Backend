using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartParking.Shared.Infrastructure.Authentication;
using SmartParking.Shared.Infrastructure.Configuration;
using SmartParking.Shared.Infrastructure.Json;
using SmartParking.Vehicle.API.DTOs;
using SmartParking.Vehicle.API.Grpc;
using SmartParking.Vehicle.API.Middlewares;
using SmartParking.Vehicle.Application;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Infrastructure;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;
using SmartParking.Vehicle.Persistence;

// Load local environment variables from .env if present
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

// =============================================
// 1. Application & Infrastructure Layers
// =============================================
builder.Services.AddVehicleApplication();
builder.Services.AddVehiclePersistence(builder.Configuration);
builder.Services.AddVehicleInfrastructure(builder.Configuration);

// =============================================
// 2. gRPC Server (service-to-service communication)
// =============================================
builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.Interceptors.Add<InternalPortInterceptor>();
});

// =============================================
// 3. REST API Controllers & Swagger UI
// =============================================
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.AddUtcIsoDateTimeConverters())
    .ConfigureApiBehaviorOptions(options =>
    {
        // Model binding errors use the same ApiResponse shape and a Vietnamese message
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .ToDictionary(
                    e => string.IsNullOrEmpty(e.Key) ? "request" : char.ToLowerInvariant(e.Key[0]) + e.Key[1..],
                    // Binding messages come from the framework in English; the field name stays in the key.
                    e => e.Value!.Errors.Select(_ => VehicleMessages.InvalidInputValue).ToArray());

            return new BadRequestObjectResult(ApiResponse.FailureResult(VehicleMessages.ValidationFailed, errors));
        };
    });
builder.Services.AddTransient<ExceptionHandlingMiddleware>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "SmartParking Vehicle API",
        Version = "v1",
        Description = "Microservice for Vehicle Management operations"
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

// =============================================
// 4. CORS & Forwarded headers (behind the ApiGateway)
// =============================================
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
{
    // XForwardedHost: links built by the API (e.g. Location on 201) point to the gateway, not to :5003
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor |
                               Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto |
                               Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedHost;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// =============================================
// 5. Authentication & Authorization
// JWT issued by Identity + single-session check in Redis (shared with Identity)
// =============================================
builder.Services.AddSessionValidatedJwtBearer(builder.Configuration);
builder.Services.AddAuthorization();

var app = builder.Build();

// =============================================
// 6. Migrate Database & Seed sample data (Development only)
// =============================================
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    try
    {
        var context = services.GetRequiredService<VehicleDbContext>();
        await context.Database.MigrateAsync();

        logger.LogInformation("Vehicle database migrated successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while migrating or seeding the Vehicle database.");
    }
}

app.UseForwardedHeaders();

// Global Exception Handling Middleware
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "SmartParking Vehicle API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();

// Map REST Controllers & gRPC Service
app.MapControllers();
app.MapGrpcService<VehicleGrpcService>();

// Health check endpoint
app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "Vehicle" }));

await app.RunAsync();
