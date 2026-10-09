using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.Application;
using SmartParking.Identity.Infrastructure;
using SmartParking.Identity.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// =============================================
// 1. Clean Architecture – Infrastructure & Application layers
// =============================================
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();

// =============================================
// 2. gRPC Server (service-to-service)
// =============================================
builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
});

// =============================================
// 4. REST API & Swagger UI
// =============================================
builder.Services.AddControllers();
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
        });
}

builder.Services.AddAuthorization();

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
        await dbContext.Database.MigrateAsync();
        await SmartParking.Identity.Infrastructure.Persistence.Seed.IdentityDataSeeder.SeedAsync(dbContext, configuration);
        logger.LogInformation("Database migrated, roles and default admin seeded successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred while migrating or seeding the database.");
    }
}

// Global exception handling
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

// Map REST Controllers
app.MapControllers();

// Map gRPC services
// app.MapGrpcService<IdentityGrpcService>();

// Health check endpoint
app.MapGet("/health", () => Results.Ok(new { Status = "Healthy", Service = "Identity" }));

app.Run();
