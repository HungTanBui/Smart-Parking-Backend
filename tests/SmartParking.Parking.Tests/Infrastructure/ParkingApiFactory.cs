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
using SmartParking.Parking.API.Controllers;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Shared.Infrastructure.Authentication;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>
/// Hosts the real Parking.API in memory against an isolated LocalDB database (migrated + seeded).
/// The Redis session store is replaced by an in-memory fake, so Redis is not needed.
/// </summary>
public class ParkingApiFactory : WebApplicationFactory<ParkingLotsController>, IAsyncLifetime
{
    public static readonly string TestDatabaseName = ResolveTestDatabaseName();

    public static readonly string TestConnectionString =
        $@"Server=(localdb)\MSSQLLocalDB;Database={TestDatabaseName};Trusted_Connection=True;TrustServerCertificate=true;MultipleActiveResultSets=true";

    public FakeSessionStore Sessions { get; } = new();
    public RecordingLotStatusNotifier Notifier { get; } = new();
    public FakeStaffDirectory StaffDirectory { get; } = new();
    public FakeTimeProvider Clock { get; } = new();
    public FakeFaceVerifier FaceVerifier { get; } = new();
    public FakeVisionFaceClient VisionFace { get; } = new();

    /// <summary>Fixed AES key of the face template protector in tests (base64 of 32 bytes).</summary>
    public const string FaceTemplateTestKey = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=";

    /// <summary>Attendance switches seen by the app; tests that change it must restore it.</summary>
    public SmartParking.Parking.Application.Features.StaffAttendance.AttendanceSettings Attendance { get; set; } = new(GeofenceEnabled: true);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureTestServices(services =>
        {
            // Database: drop the app's registration (which points at the .env / appsettings DB) and use the test DB
            RemoveAll(services, typeof(DbContextOptions<ParkingDbContext>));
            RemoveAll(services, typeof(IDbContextOptionsConfiguration<ParkingDbContext>));
            services.AddDbContext<ParkingDbContext>(options =>
                options.UseSqlServer(
                    TestConnectionString,
                    b => b.MigrationsAssembly(typeof(ParkingDbContext).Assembly.FullName))
                    .AddInterceptors(new Shifts.ShiftTestData.MissingPositionsInterceptor()));

            // The attendance API tests cover the geofence, so it is on here (off by default); a test may switch it off
            RemoveAll(services, typeof(SmartParking.Parking.Application.Features.StaffAttendance.AttendanceSettings));
            services.AddTransient(_ => Attendance);

            RemoveAll(services, typeof(ISessionValidator));
            services.AddSingleton<ISessionValidator>(Sessions);

            RemoveAll(services, typeof(ILotStatusChangedNotifier));
            services.AddSingleton<ILotStatusChangedNotifier>(Notifier);

            services.PostConfigure<SessionValidationOptions>(o => o.AllowWhenRedisUnavailable = false);

            // Staff names: no Identity gRPC in tests
            RemoveAll(services, typeof(IStaffDirectory));
            services.AddSingleton<IStaffDirectory>(StaffDirectory);

            RemoveAll(services, typeof(TimeProvider));
            services.AddSingleton<TimeProvider>(Clock);

            RemoveAll(services, typeof(IFaceVerifier));
            services.AddSingleton<IFaceVerifier>(FaceVerifier);

            RemoveAll(services, typeof(IVisionFaceClient));
            services.AddSingleton<IVisionFaceClient>(VisionFace);
            RemoveAll(services, typeof(IFaceTemplateProtector));
            services.AddSingleton<IFaceTemplateProtector>(new SmartParking.Parking.Infrastructure.Face.AesGcmFaceTemplateProtector(
                Microsoft.Extensions.Options.Options.Create(new SmartParking.Parking.Infrastructure.Face.FaceTemplateOptions
                {
                    EncryptionKey = FaceTemplateTestKey
                })));
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ParkingDbContext>();

        // Safety guard: never reset anything but the dedicated test database
        var databaseName = db.Database.GetDbConnection().Database;
        if (databaseName != TestDatabaseName)
        {
            throw new InvalidOperationException($"Refusing to use database '{databaseName}'. Tests must use '{TestDatabaseName}'.");
        }

        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        await ParkingDataSeeder.SeedAsync(db);
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    /// <summary>Signs a JWT exactly like Identity's JwtProvider (same settings and claims, role as ClaimTypes.Role).</summary>
    public string CreateToken(Guid userId, Guid sessionId, string role)
    {
        var configuration = Services.GetRequiredService<IConfiguration>();
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["JwtSettings:Secret"]!));

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, $"{userId:N}@gmail.com"),
            new(ClaimTypes.Email, $"{userId:N}@gmail.com"),
            new("fullName", "Test User"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Sid, sessionId.ToString()),
            new("sessionId", sessionId.ToString()),
            new(ClaimTypes.Role, role)
        };

        var token = new JwtSecurityToken(
            issuer: configuration["JwtSettings:Issuer"],
            audience: configuration["JwtSettings:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public async Task<T> WithDbAsync<T>(Func<ParkingDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ParkingDbContext>();
        return await action(db);
    }

    private static void RemoveAll(IServiceCollection services, Type serviceType)
    {
        foreach (var d in services.Where(d => d.ServiceType == serviceType).ToList())
        {
            services.Remove(d);
        }
    }

    /// <summary>
    /// Resolves and validates the dedicated Parking integration-test database name.
    /// </summary>
    /// <returns>The safe test database name.</returns>
    private static string ResolveTestDatabaseName()
    {
        var configuredName = Environment.GetEnvironmentVariable("PARKING_TEST_DB");
        if (configuredName is null)
        {
            return "SmartParking_Parking_Tests";
        }

        if (!configuredName.StartsWith("SP_Parking_Tests", StringComparison.Ordinal) &&
            !string.Equals(configuredName, "SmartParking_Parking_Tests", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "PARKING_TEST_DB must start with 'SP_Parking_Tests' or equal 'SmartParking_Parking_Tests'.");
        }

        return configuredName;
    }
}

[CollectionDefinition(Name)]
public class ParkingApiCollection : ICollectionFixture<ParkingApiFactory>
{
    public const string Name = "Parking API";
}

/// <summary>
/// Tests that create and drop their own LocalDB databases. They run alone (not in parallel with the API
/// collection): concurrent CREATE/DROP DATABASE on LocalDB blocks other queries and caused timeouts.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class IsolatedDatabaseCollection
{
    public const string Name = "Isolated LocalDB databases";
}
