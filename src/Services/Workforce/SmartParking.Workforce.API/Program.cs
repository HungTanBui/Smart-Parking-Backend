using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Shared.Contracts.Seed;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Infrastructure.Authentication;
using SmartParking.Shared.Infrastructure.Configuration;
using SmartParking.Shared.Infrastructure.Json;
using SmartParking.Workforce.API.Authorization;
using SmartParking.Workforce.API.Grpc;
using SmartParking.Workforce.API.Middlewares;
using SmartParking.Workforce.Application;
using SmartParking.Workforce.Application.Common.Constants;
using SmartParking.Workforce.Application.Common.Models.Exceptions;
using SmartParking.Workforce.Infrastructure;
using SmartParking.Workforce.Persistence;
using SmartParking.Workforce.Persistence.Context;
using SmartParking.Workforce.Persistence.Seed;

// Workforce service: shifts, duty positions, schedule, attendance, corrections, face enrollment and payroll.
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.AddUtcIsoDateTimeConverters();
        // Enums are read by name ("FullTime") or number
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        // Model binding errors (bad JSON, wrong types) use the same error format as validation errors
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .GroupBy(e => FieldName(e.Key))
                .ToDictionary(g => g.Key, g => g.SelectMany(e => e.Value!.Errors).Select(_ => CommonMessages.InvalidInputValue).ToArray());
            return new BadRequestObjectResult(new ErrorMessage
            {
                Success = false,
                Message = CommonMessages.ValidationFailed,
                ErrorCode = CommonErrorCodes.ValidationError,
                Errors = errors
            });
        };
    });
builder.Services.AddTransient<ExceptionHandlingMiddleware>();
builder.Services.AddSingleton<InternalPortInterceptor>();
builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.Interceptors.Add<InternalPortInterceptor>();
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "SmartParking Workforce API",
        Version = "v1",
        Description = "Shifts, schedule, attendance, face enrollment and payroll of parking lot staff"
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
        { new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer"), new List<string>() }
    });
});

// Authentication: JWT issued by Identity + single-session check in Redis (same as the other services).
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

builder.Services.AddWorkforceApplication();
builder.Services.AddWorkforcePersistence(builder.Configuration);
builder.Services.AddWorkforceInfrastructure(builder.Configuration);

builder.Services.AddCors(options =>
    options.AddPolicy("AllowAll", policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor |
                               Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto |
                               Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedHost;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    var context = services.GetRequiredService<WorkforceDbContext>();
    try
    {
        await context.Database.MigrateAsync();
        logger.LogInformation("Workforce database migrated successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while migrating the Workforce database.");
    }

    // Payroll cannot work without statutory rules, a pay scale and the holidays: seeded into empty tables everywhere.
    try
    {
        var added = await PayrollSeeder.SeedDefaultsAsync(context, DateTimeOffset.UtcNow);
        logger.LogInformation("Payroll defaults seeded: {Count} rows.", added);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while seeding the payroll defaults.");
    }

    // Demo schedule for the demo lots (Development by default; DEMO_DATA_ENABLED=false turns it off).
    if (DemoAccounts.IsEnabled(app.Configuration[DemoAccounts.EnabledKey], app.Environment.IsDevelopment()))
    {
        try
        {
            var parking = services.GetRequiredService<ParkingLotGrpc.ParkingLotGrpcClient>();
            var added = await DemoScheduleSeeder.SeedAsync(context, code => ResolveLotIdAsync(parking, code), DateTimeOffset.UtcNow);
            logger.LogInformation("Demo schedule seeded: {Count} new shift assignments.", added);
            var profiles = await PayrollSeeder.SeedDemoProfilesAsync(context, DateTimeOffset.UtcNow);
            logger.LogInformation("Demo salary profiles seeded: {Count}.", profiles);
            var history = await DemoRequestsSeeder.SeedAsync(context, code => ResolveLotIdAsync(parking, code), DateTimeOffset.UtcNow);
            logger.LogInformation("Demo attendance history and requests seeded: {Count} shifts.", history);
            var demoLots = new List<(Guid, Guid)>();
            foreach (var (code, manager) in new[] { (DemoScheduleSeeder.UndergroundLotCode, DemoAccounts.Manager.UserId), (DemoScheduleSeeder.OutdoorLotCode, DemoAccounts.OutdoorManager.UserId) })
            {
                if (await ResolveLotIdAsync(parking, code) is { } lotId)
                {
                    demoLots.Add((lotId, manager));
                }
            }

            var periods = await SmartParking.Workforce.API.Seed.DemoPayrollSeeder.SeedAsync(
                services.GetRequiredService<MediatR.ISender>(), demoLots, DateTimeOffset.UtcNow);
            logger.LogInformation("Demo payroll periods seeded: {Count}.", periods);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while seeding the demo schedule.");
        }
    }
}

app.UseForwardedHeaders();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "SmartParking Workforce API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGrpcService<WorkforceGrpcService>();
app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "Workforce" }));

await app.RunAsync();

// Turns a model-binding key like "$.items[0].name" into "name".
static string FieldName(string key)
{
    var name = key.TrimStart('$', '.');
    var dot = name.LastIndexOf('.');
    if (dot >= 0)
    {
        name = name[(dot + 1)..];
    }

    return string.IsNullOrEmpty(name) ? "request" : char.ToLowerInvariant(name[0]) + name[1..];
}

// Asks Parking for a lot id by lot code; null when the lot does not exist or Parking cannot be reached.
static async Task<Guid?> ResolveLotIdAsync(ParkingLotGrpc.ParkingLotGrpcClient parking, string lotCode)
{
    try
    {
        var lot = await parking.GetParkingLotByIdAsync(new GetParkingLotByIdRequest { ParkingLotId = lotCode });
        return Guid.TryParse(lot.ParkingLotId, out var id) ? id : null;
    }
    catch (Grpc.Core.RpcException)
    {
        return null;
    }
}

/// <summary>Entry point; partial so integration tests can use WebApplicationFactory&lt;Program&gt;.</summary>
public partial class Program;
