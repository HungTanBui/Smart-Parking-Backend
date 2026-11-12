using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartParking.Notification.API.Grpc;
using SmartParking.Notification.API.Hubs;
using SmartParking.Notification.API.Middlewares;
using SmartParking.Notification.Application;
using SmartParking.Notification.Application.Common;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Infrastructure;
using SmartParking.Notification.Persistence;
using SmartParking.Notification.Persistence.Context;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Shared.Contracts.Responses;
using SmartParking.Shared.Infrastructure.Authentication;
using SmartParking.Shared.Infrastructure.Configuration;
using SmartParking.Shared.Infrastructure.Json;

DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddNotificationApplication();
builder.Services.AddNotificationPersistence(builder.Configuration);
builder.Services.AddNotificationInfrastructure(builder.Configuration);

builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.Interceptors.Add<InternalPortInterceptor>();
});
builder.Services.AddSignalR()
    .AddJsonProtocol(options => options.PayloadSerializerOptions.AddUtcIsoDateTimeConverters());
builder.Services.AddSingleton<INotificationPusher, SignalRNotificationPusher>();

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.AddUtcIsoDateTimeConverters())
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            // An empty body reports both "" and "request"; group so both land under one key instead of throwing.
            var errors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .GroupBy(e => string.IsNullOrEmpty(e.Key) ? "request" : char.ToLowerInvariant(e.Key[0]) + e.Key[1..])
                .ToDictionary(g => g.Key, g => g.SelectMany(e => e.Value!.Errors.Select(x => x.ErrorMessage)).ToArray());
            return new BadRequestObjectResult(ApiResponse<object>.Fail(NotificationMessages.ValidationFailed, CommonErrorCodes.ValidationError, errors));
        };
    });

builder.Services.AddTransient<ExceptionHandlingMiddleware>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "SmartParking Notification API",
        Version = "v1",
        Description = "Microservice for Notification Management, Real-time SignalR Pushes and Email Alerts"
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
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor |
                               Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto |
                               Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedHost;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddSessionValidatedJwtBearer(builder.Configuration);
// Browsers cannot set headers on a WebSocket, so SignalR sends the JWT as ?access_token=; accept it on the hub path only.
builder.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
{
    var inner = options.Events.OnMessageReceived;
    options.Events.OnMessageReceived = context =>
    {
        var token = context.Request.Query["access_token"].ToString();
        if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments(NotificationHub.Path))
        {
            context.Token = token;
        }

        return inner(context);
    };
});
builder.Services.AddAuthorization();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        await scope.ServiceProvider.GetRequiredService<NotificationDbContext>().Database.MigrateAsync();
        logger.LogInformation("Notification database migrated successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while migrating the Notification database.");
    }
}

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "SmartParking Notification API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger"));
// Logout does not revoke the hub connection: it ends when the FE disconnects on logout or when the access token expires (this flag).
app.MapHub<NotificationHub>(NotificationHub.Path, options => options.CloseOnAuthenticationExpiration = true);
// Internal only: answer gRPC on the gRPC port, which compose exposes to the network but never publishes.
app.MapGrpcService<NotificationGrpcService>().RequireHost($"*:{NotificationGrpcService.GrpcPort(app.Configuration)}");
app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "Notification" }));

await app.RunAsync();

/// <summary>
/// Partial Program class for WebApplicationFactory testing.
/// </summary>
public partial class Program { }
