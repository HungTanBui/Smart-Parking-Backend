using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.API.BackgroundServices;
using SmartParking.Booking.API.Grpc;
using SmartParking.Booking.API.Middlewares;
using SmartParking.Booking.Application;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Infrastructure;
using SmartParking.Booking.Persistence;
using SmartParking.Booking.Persistence.Context;
using SmartParking.Shared.Contracts.Responses;
using SmartParking.Shared.Grpc.Security;
using SmartParking.Shared.Infrastructure.Auditing;
using SmartParking.Shared.Infrastructure.Authentication;
using SmartParking.Shared.Infrastructure.Configuration;
using SmartParking.Shared.Infrastructure.Json;

DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddBookingApplication();
builder.Services.AddBookingPersistence(builder.Configuration);
builder.Services.AddAuditTrail<BookingDbContext>();
builder.Services.AddBookingInfrastructure(builder.Configuration, bus =>
{
    bus.AddEntityFrameworkOutbox<BookingDbContext>(o =>
    {
        o.UseSqlServer();
        o.UseBusOutbox();
    });
    bus.AddConfigureEndpointsCallback((context, _, endpoint) => endpoint.UseEntityFrameworkOutbox<BookingDbContext>(context));
});

builder.Services.AddSingleton<InternalPortInterceptor>();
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
                    e => e.Value!.Errors.Select(_ => ErrorCodes.MSG_VALIDATION_FAILED).ToArray());

            return new BadRequestObjectResult(ApiResponse<object>.Fail(ErrorCodes.MSG_VALIDATION_FAILED, errors));
        };
    });

builder.Services.AddHostedService<ReservationExpirationWorker>();
builder.Services.AddHostedService<SubscriptionExpiryReminderWorker>();
builder.Services.AddTransient<ExceptionHandlingMiddleware>();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "SmartParking Booking API",
        Version = "v1",
        Description = "Microservice for managing parking slot reservations and payment holds"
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

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    try
    {
        var context = services.GetRequiredService<BookingDbContext>();
        await context.Database.MigrateAsync();
        logger.LogInformation("Booking database migrated successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while migrating the Booking database.");
    }
}

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "SmartParking Booking API v1");
        c.RoutePrefix = "swagger";
    });
}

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
app.MapGrpcService<BookingGrpcService>();
app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "Booking" }));

await app.RunAsync();
