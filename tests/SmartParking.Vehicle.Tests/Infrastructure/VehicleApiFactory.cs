using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Shared.Infrastructure.Authentication;
using SmartParking.Vehicle.API.Controllers;
using SmartParking.Vehicle.Infrastructure.Persistence.Context;
using SmartParking.Vehicle.Application.Interfaces;


namespace SmartParking.Vehicle.Tests.Infrastructure;

/// <summary>
/// Hosts the real Vehicle.API in memory against an isolated LocalDB database.
/// Session store, image storage and usage checker are replaced by in-memory fakes,
/// so neither Redis nor Cloudinary is used.
/// </summary>
public class VehicleApiFactory : WebApplicationFactory<VehiclesController>, IAsyncLifetime
{
    public const string TestDatabaseName = "SmartParking_Vehicle_Tests";

    public static readonly string TestConnectionString =
        $@"Server=(localdb)\MSSQLLocalDB;Database={TestDatabaseName};Trusted_Connection=True;TrustServerCertificate=true;MultipleActiveResultSets=true";

    public FakeSessionStore Sessions { get; } = new();
    public InMemoryVehicleImageStorage Images { get; } = new();
    public FakeVehicleUsageChecker Usage { get; } = new();
    public FakeOcrService Ocr { get; } = new();
    public FakeUserLookupService Users { get; } = new();
    public FakeVehicleNotificationSender Notifications { get; } = new();

    /// <summary>Value of SessionValidation:AllowWhenRedisUnavailable for this host.</summary>
    public bool AllowWhenRedisUnavailable { get; init; }

    /// <summary>Only the shared collection fixture drops and recreates the test database.</summary>
    public bool ResetDatabase { get; init; } = true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // Own signing key: do not depend on a .env file or on another test having loaded one first.
        builder.UseSetting("JwtSettings:Secret", "vehicle-tests-signing-key-not-a-real-secret-0123456789");

        builder.ConfigureTestServices(services =>
        {
            // Database: drop the app's registration (which points at the .env DB) and use the test DB
            RemoveAll(services, typeof(DbContextOptions<VehicleDbContext>));
            RemoveAll(services, typeof(IDbContextOptionsConfiguration<VehicleDbContext>));
            services.AddDbContext<VehicleDbContext>(options =>
                options.UseSqlServer(
                    TestConnectionString,
                    b => b.MigrationsAssembly(typeof(VehicleDbContext).Assembly.FullName)));

            RemoveAll(services, typeof(ISessionValidator));
            services.AddSingleton<ISessionValidator>(Sessions);

            RemoveAll(services, typeof(IVehicleImageStorage));
            services.AddSingleton<IVehicleImageStorage>(Images);

            RemoveAll(services, typeof(IVehicleUsageChecker));
            services.AddSingleton<IVehicleUsageChecker>(Usage);

            RemoveAll(services, typeof(IOcrService));
            services.AddSingleton<IOcrService>(Ocr);

            RemoveAll(services, typeof(IUserLookupService));
            services.AddSingleton<IUserLookupService>(Users);

            RemoveAll(services, typeof(IVehicleNotificationSender));
            services.AddSingleton<IVehicleNotificationSender>(Notifications);

            services.PostConfigure<SessionValidationOptions>(o => o.AllowWhenRedisUnavailable = AllowWhenRedisUnavailable);
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VehicleDbContext>();

        // Safety guard: never reset anything but the dedicated test database
        var databaseName = db.Database.GetDbConnection().Database;
        if (databaseName != TestDatabaseName)
        {
            throw new InvalidOperationException($"Refusing to use database '{databaseName}'. Tests must use '{TestDatabaseName}'.");
        }

        if (ResetDatabase)
        {
            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();
        }
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    /// <summary>Signs a JWT exactly like Identity does (same JwtSettings, sub + sid claims).</summary>
    public string CreateToken(Guid userId, Guid sessionId, DateTime? expiresUtc = null)
    {
        var configuration = Services.GetRequiredService<IConfiguration>();
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["JwtSettings:Secret"]!));

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, $"{userId:N}@gmail.com"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Sid, sessionId.ToString()),
            new("sessionId", sessionId.ToString()),
            new(ClaimTypes.Role, "User")
        };

        var token = new JwtSecurityToken(
            issuer: configuration["JwtSettings:Issuer"],
            audience: configuration["JwtSettings:Audience"],
            claims: claims,
            expires: expiresUtc ?? DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public async Task<T> WithDbAsync<T>(Func<VehicleDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VehicleDbContext>();
        return await action(db);
    }

    private static void RemoveAll(IServiceCollection services, Type serviceType)
    {
        foreach (var d in services.Where(d => d.ServiceType == serviceType).ToList())
        {
            services.Remove(d);
        }
    }
}

[CollectionDefinition(Name)]
public class VehicleApiCollection : ICollectionFixture<VehicleApiFactory>
{
    public const string Name = "Vehicle API";
}
