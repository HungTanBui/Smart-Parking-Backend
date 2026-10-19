using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Shared.Infrastructure.Configuration;
using SmartParking.Vehicle.API.Grpc;
using SmartParking.Vehicle.API.Middlewares;
using SmartParking.Vehicle.Application;
using SmartParking.Vehicle.Infrastructure;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;
using SmartParking.Vehicle.Infrastructure.Persistence.Seed;

// Load local environment variables from .env if present
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

// =============================================
// 1. Application & Infrastructure Layers
// =============================================
builder.Services.AddVehicleApplication();
builder.Services.AddVehicleInfrastructure(builder.Configuration);

// =============================================
// 2. gRPC Server (service-to-service communication)
// =============================================
builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
});

// =============================================
// 3. REST API Controllers & Swagger UI
// =============================================
builder.Services.AddControllers();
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
// 4. CORS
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

// =============================================
// 5. Authentication & Authorization (JWT)
// =============================================
var jwtSecret = builder.Configuration["JwtSettings:Secret"]
    ?? "SuperSecretKeyForSmartParkingSystem_MakeItAtLeast32BytesLong!";
var jwtIssuer = builder.Configuration["JwtSettings:Issuer"] ?? "SmartParking.Identity";
var jwtAudience = builder.Configuration["JwtSettings:Audience"] ?? "SmartParking.Clients";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// =============================================
// 6. Auto-create / Migrate Database & Seed Initial Data
// =============================================
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    try
    {
        var context = services.GetRequiredService<VehicleDbContext>();
        await context.Database.MigrateAsync();
        await VehicleDataSeeder.SeedAsync(context);
        logger.LogInformation("Vehicle database verified and seeded successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while creating or seeding the Vehicle database.");
    }
}

// Global Exception Handling Middleware
app.UseExceptionHandler("/Error");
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

app.Run();
