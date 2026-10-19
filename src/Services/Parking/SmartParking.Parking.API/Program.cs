using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application;
using SmartParking.Parking.Infrastructure;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Shared.Infrastructure.Configuration;

// Load local environment variables from .env if present
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

// Add Services
builder.Services.AddControllers();
builder.Services.AddTransient<SmartParking.Parking.API.Middlewares.ExceptionHandlingMiddleware>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// SignalR
builder.Services.AddSignalR();

// Application & Infrastructure Layers
builder.Services.AddParkingApplication();
builder.Services.AddParkingInfrastructure(builder.Configuration);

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

var app = builder.Build();

// Auto-create database & Seed initial 3D parking lot data
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<ParkingDbContext>();
    try
    {
        await context.Database.EnsureCreatedAsync();
        await ParkingDataSeeder.SeedAsync(context);
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while seeding the parking database.");
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Global exception handling
app.UseExceptionHandler("/Error");
app.UseMiddleware<SmartParking.Parking.API.Middlewares.ExceptionHandlingMiddleware>();

app.UseCors("AllowAll");
app.UseAuthorization();

app.MapControllers();
app.MapHub<ParkingHub>("/hubs/parking");

app.Run();
