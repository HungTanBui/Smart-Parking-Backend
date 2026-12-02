using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartParking.Session.API.BackgroundServices;
using SmartParking.Session.API.Grpc;
using SmartParking.Session.API.Middlewares;
using SmartParking.Session.Application;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Infrastructure;
using SmartParking.Session.Persistence;
using SmartParking.Session.Persistence.Context;
using SmartParking.Shared.Grpc.Security;
using SmartParking.Shared.Infrastructure.Auditing;
using SmartParking.Shared.Infrastructure.Authentication;
using SmartParking.Shared.Infrastructure.Configuration;
using SmartParking.Shared.Infrastructure.Json;

DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSessionApplication();
builder.Services.AddSessionPersistence(builder.Configuration);
builder.Services.AddAuditTrail<SessionDbContext>();
builder.Services.AddSessionInfrastructure(builder.Configuration);

builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.Interceptors.Add<InternalPortInterceptor>();
});

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.AddUtcIsoDateTimeConverters())
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .ToDictionary(
                    e => string.IsNullOrEmpty(e.Key) ? "request" : char.ToLowerInvariant(e.Key[0]) + e.Key[1..],
                    // Binding messages come from the framework in English; the field name stays in the key.
                    e => e.Value!.Errors.Select(_ => SessionMessages.InvalidInputValue).ToArray());

            return new BadRequestObjectResult(ApiResponse<object>.Fail(SessionMessages.ValidationFailed, errors));
        };
    });

builder.Services.AddTransient<ExceptionHandlingMiddleware>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "SmartParking Session API",
        Version = "v1",
        Description = "Microservice for Parking Session operations"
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
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

builder.Services.AddTrustedForwardedHeaders(builder.Configuration, includeHost: true);

builder.Services.AddSessionValidatedJwtBearer(builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.Configure<OverstayMonitorOptions>(options =>
{
    builder.Configuration.GetSection(OverstayMonitorOptions.SectionName).Bind(options);
    if (bool.TryParse(Environment.GetEnvironmentVariable("OVERSTAY_MONITOR_ENABLED"), out var enabled))
    {
        options.Enabled = enabled;
    }

    if (int.TryParse(Environment.GetEnvironmentVariable("OVERSTAY_MONITOR_POLL_SECONDS"), out var pollSeconds) && pollSeconds > 0)
    {
        options.PollIntervalSeconds = pollSeconds;
    }

    if (int.TryParse(Environment.GetEnvironmentVariable("OVERSTAY_MONITOR_PRE_EXPIRY_MINUTES"), out var preExpiryMinutes) && preExpiryMinutes > 0)
    {
        options.PreExpiryWarningMinutes = preExpiryMinutes;
    }
});
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<OverstayMonitorOptions>>().Value);
builder.Services.AddHostedService<CheckoutSyncWorker>();
builder.Services.AddHostedService<SessionOverstayMonitorWorker>();
builder.Services.AddHostedService<LostTicketDocumentRetentionWorker>();

var app = builder.Build();

// Force key validation before accepting requests; production must supply the active encryption key.
_ = app.Services.GetRequiredService<SmartParking.Session.Application.Common.Interfaces.ILostTicketDocumentProtector>();

// Lost-ticket documents live only on Supabase; outside Development a missing destination must stop startup.
if (!app.Environment.IsDevelopment())
{
    var supabaseSettings = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<SmartParking.Session.Infrastructure.Storage.SupabaseSessionStorageSettings>>().Value;
    SmartParking.Session.Infrastructure.Storage.SupabaseLostTicketDocumentStorage.EnsureConfiguredOutsideDevelopment(supabaseSettings, isDevelopment: false);
}

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    try
    {
        var context = services.GetRequiredService<SessionDbContext>();
        await context.Database.MigrateAsync();
        logger.LogInformation("Session database migrated successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while migrating the Session database.");
    }
}

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "SmartParking Session API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseExceptionHandler("/Error");
app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseCors("AllowAll");
app.Use(async (context, next) =>
{
    var bypass = string.Equals(
        context.Request.Headers[DemoShiftBypassContext.HeaderName],
        "true",
        StringComparison.OrdinalIgnoreCase);
    using (DemoShiftBypassContext.BeginScope(bypass))
    {
        await next();
    }
});
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGrpcService<SessionGrpcService>();
app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "Session" }));

await app.RunAsync();
