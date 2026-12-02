using SmartParking.Shared.Contracts.Seed;
using SmartParking.Shared.Contracts.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Infrastructure;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Persistence;
using SmartParking.Shared.Infrastructure.Authentication;
using SmartParking.Shared.Infrastructure.Auditing;
using SmartParking.Shared.Infrastructure.Configuration;
using SmartParking.Shared.Infrastructure.Json;

// Load local environment variables from .env if present
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

// Add Services
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.AddUtcIsoDateTimeConverters())
    .ConfigureApiBehaviorOptions(options =>
    {
        // Model binding errors (bad JSON, wrong types) use the same error format as validation errors
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .GroupBy(e => FieldName(e.Key))
                .ToDictionary(
                    g => g.Key,
                    g => g.SelectMany(e => e.Value!.Errors)
                          // Binding messages come from the framework in English; the field name stays in the key.
                          .Select(_ => ParkingLotMessages.InvalidInputValue)
                          .ToArray());

            return new BadRequestObjectResult(new ErrorMessage
            {
                Success = false,
                Message = ErrorCodes.MSG_VALIDATION_FAILED,
                ErrorCode = ErrorCodes.CODE_VALIDATION_FAILED,
                Errors = errors
            });
        };
    });
builder.Services.AddTransient<SmartParking.Parking.API.Middlewares.ExceptionHandlingMiddleware>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Example: \"Bearer {token}\"",
        Name = "Authorization",
        In = Microsoft.OpenApi.ParameterLocation.Header,
        Type = Microsoft.OpenApi.SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(doc => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", doc),
            new List<string>()
        }
    });
});

// SignalR & gRPC
builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    });
builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.Interceptors.Add<SmartParking.Parking.API.Grpc.InternalPortInterceptor>();
});

// Authentication: JWT issued by Identity + single-session check in Redis (shared with Vehicle).
// Registered before Infrastructure so its Redis connection (short timeouts) is the one used.
builder.Services.AddAuditTrail<SmartParking.Parking.Infrastructure.Persistence.Context.ParkingDbContext>();
builder.Services.AddSessionValidatedJwtBearer(builder.Configuration);
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthorizationPolicies.AdminOnly, policy => policy
        .RequireAuthenticatedUser()
        .RequireRole(AuthorizationPolicies.AdminRole));
    options.AddPolicy(AuthorizationPolicies.ManagerOnly, policy => policy
        .RequireAuthenticatedUser()
        .RequireRole(AuthorizationPolicies.ManagerRole));
});
builder.Services.AddScoped<ManagedLotAccessFilter>();
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, JsonAuthorizationResultHandler>();

// Application & Infrastructure Layers
builder.Services.AddParkingApplication();
builder.Services.AddParkingPersistence(builder.Configuration);
builder.Services.AddParkingInfrastructure(builder.Configuration);
builder.Services.AddScoped<SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier, SignalRLotStatusChangedNotifier>();
// Releases expired Reserved slot holds (e.g., no-show paid bookings past EndTime) back to Available.
builder.Services.AddHostedService<SmartParking.Parking.API.BackgroundServices.ExpiredSlotHoldCleanupWorker>();
// Reservation expiration is now handled by SmartParking.Booking.API.
builder.Services.AddHostedService<SmartParking.Parking.API.BackgroundServices.MqttSensorSubscriberWorker>();
builder.Services.AddHostedService<SmartParking.Parking.API.BackgroundServices.SensorAutoSimulationWorker>();

// CORS for Frontend & SignalR
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

// XForwardedHost: links built by the API (e.g. Location on 201) point to the gateway, not to :5002
builder.Services.AddTrustedForwardedHeaders(builder.Configuration, includeHost: true);

var app = builder.Build();

// Apply migrations (a failure stops startup), then seed the 3D sample lot
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<ParkingDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    await ParkingDatabaseInitializer.MigrateAsync(context, app.Environment.IsDevelopment(), logger);

    try
    {
        await ParkingDataSeeder.SeedAsync(context);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while seeding the parking database.");
    }

    // Demo lot owners and staff on duty (Development by default). The demo schedule itself is seeded by Workforce.
    if (DemoAccounts.IsEnabled(app.Configuration[DemoAccounts.EnabledKey], app.Environment.IsDevelopment()))
    {
        try
        {
            var added = await DemoLotStaffSeeder.SeedAsync(context, DateTimeOffset.UtcNow);
            logger.LogInformation("Demo lot staff seeded: {Count} new staff assignments.", added);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while seeding the demo lot staff.");
        }
    }

    try
    {
        var marked = await PenaltySlotSeeder.SeedAsync(context, logger);
        logger.LogInformation("Penalty slots seeded: {Count} slots marked.", marked);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while seeding penalty slots.");
    }
}

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Global exception handling
app.UseExceptionHandler("/Error");
app.UseMiddleware<SmartParking.Parking.API.Middlewares.ExceptionHandlingMiddleware>();

app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGrpcService<SmartParking.Parking.API.Grpc.ParkingLotGrpcService>();
app.MapHub<ParkingHub>("/hubs/parking");

await app.RunAsync();

// "$.latitude" / "request.Name" / "" -> "latitude" / "name" / "request"
static string FieldName(string key)
{
    var name = key.TrimStart('$', '.');
    var dot = name.LastIndexOf('.');
    if (dot >= 0) name = name[(dot + 1)..];
    return string.IsNullOrEmpty(name) ? "request" : char.ToLowerInvariant(name[0]) + name[1..];
}
