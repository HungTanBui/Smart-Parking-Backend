using MassTransit;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.API.Grpc;
using SmartParking.Payment.API.Middlewares;
using SmartParking.Payment.API.RateLimiting;
using SmartParking.Payment.Application;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Infrastructure;
using SmartParking.Payment.Persistence;
using SmartParking.Payment.Persistence.Context;
using SmartParking.Shared.Contracts.Responses;
using SmartParking.Shared.Grpc.Security;
using SmartParking.Shared.Infrastructure.Auditing;
using SmartParking.Shared.Infrastructure.Authentication;
using SmartParking.Shared.Infrastructure.Configuration;
using SmartParking.Shared.Infrastructure.Json;

DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPaymentApplication();
builder.Services.AddPaymentPersistence(builder.Configuration);
builder.Services.AddAuditTrail<PaymentDbContext>();
builder.Services.AddPaymentInfrastructure(builder.Configuration, bus =>
{
    bus.AddEntityFrameworkOutbox<PaymentDbContext>(o =>
    {
        o.UseSqlServer();
        o.UseBusOutbox();
    });
    bus.AddConfigureEndpointsCallback((context, _, endpoint) => endpoint.UseEntityFrameworkOutbox<PaymentDbContext>(context));
});

builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.Interceptors.Add<InternalPortInterceptor>();
});

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.AddUtcIsoDateTimeConverters();
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .ToDictionary(
                    e => string.IsNullOrEmpty(e.Key) ? "request" : char.ToLowerInvariant(e.Key[0]) + e.Key[1..],
                    e => e.Value!.Errors.Select(x => x.ErrorMessage).ToArray());

            return new BadRequestObjectResult(ApiResponse<object>.Fail(ErrorCodes.MSG_VALIDATION_FAILED, ErrorCodes.CODE_VALIDATION_FAILED, errors));
        };
    });

builder.Services.AddTransient<ExceptionHandlingMiddleware>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "SmartParking Payment API",
        Version = "v1",
        Description = "Microservice for Payment Processing and VNPAY Gateway Integration"
    });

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
builder.Services.AddRecipientLookupRateLimit(builder.Configuration);

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    try
    {
        var context = services.GetRequiredService<PaymentDbContext>();
        await context.Database.MigrateAsync();
        logger.LogInformation("Payment database migrated successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while migrating the Payment database.");
    }
}

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "SmartParking Payment API v1");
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
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger"));
app.MapGrpcService<PaymentGrpcService>();
app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "Payment" }));

await app.RunAsync();

/// <summary>
/// Partial Program class for WebApplicationFactory testing.
/// </summary>
public partial class Program { }

