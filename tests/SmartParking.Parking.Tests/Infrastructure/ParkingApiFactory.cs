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
using SmartParking.Parking.Application.DTOs;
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

    /// <summary>Workforce service stand-in (shifts and attendance live in the Workforce service).</summary>
    public RecordingWorkforceGateway Workforce { get; } = new();

    /// <summary>Booking service snapshot stand-in for dashboard live slot reconciliation tests.</summary>
    public FakeLotBookingSnapshotGateway BookingSnapshots { get; } = new();

    /// <summary>Payment service stand-in for dashboard revenue tests.</summary>
    public FakeLotRevenueGateway RevenueGateway { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // Own signing key: do not depend on a .env file or on another test having loaded one first.
        builder.UseSetting("JwtSettings:Secret", "parking-tests-signing-key-not-a-real-secret-0123456789");
        builder.UseSetting("MqttSettings:Enabled", "false");

        builder.ConfigureTestServices(services =>
        {
            // Database: drop the app's registration (which points at the .env / appsettings DB) and use the test DB
            RemoveAll(services, typeof(DbContextOptions<ParkingDbContext>));
            RemoveAll(services, typeof(IDbContextOptionsConfiguration<ParkingDbContext>));
            services.AddDbContext<ParkingDbContext>(options =>
                options.UseSqlServer(
                    TestConnectionString,
                    b => b.MigrationsAssembly(typeof(ParkingDbContext).Assembly.FullName)));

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

            RemoveAll(services, typeof(IWorkforceGateway));
            services.AddSingleton<IWorkforceGateway>(Workforce);

            RemoveAll(services, typeof(ILotBookingSnapshotGateway));
            services.AddSingleton<ILotBookingSnapshotGateway>(BookingSnapshots);

            RemoveAll(services, typeof(ILotRevenueGateway));
            services.AddSingleton<ILotRevenueGateway>(RevenueGateway);
        });
    }

    /// <summary>
    /// Drops the dedicated test database, starts the host, then migrates and seeds a fresh database.
    /// </summary>
    /// <returns>The completed task.</returns>
    public async Task InitializeAsync()
    {
        // Startup migrates the database before this method can reset it, so a test database left behind with a
        // migration history that no longer exists in the code would fail every API test. Drop it before the host starts.
        await DropTestDatabaseAsync();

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

    /// <summary>
    /// Drops the dedicated test database without starting the API host.
    /// </summary>
    /// <returns>The completed task.</returns>
    private static async Task DropTestDatabaseAsync()
    {
        var options = new DbContextOptionsBuilder<ParkingDbContext>()
            .UseSqlServer(TestConnectionString)
            .Options;
        await using var db = new ParkingDbContext(options);
        await db.Database.EnsureDeletedAsync();
    }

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

/// <summary>
/// Configurable test double for Booking gRPC live slot snapshots.
/// </summary>
public sealed class FakeLotBookingSnapshotGateway : ILotBookingSnapshotGateway
{
    private readonly Dictionary<Guid, IReadOnlyList<LiveSlotBookingSnapshot>> _byLot = new();

    public void SetBookings(Guid lotId, params LiveSlotBookingSnapshot[] snapshots) =>
        _byLot[lotId] = snapshots;

    public void Clear() => _byLot.Clear();

    public Task<IReadOnlyList<LiveSlotBookingSnapshot>> GetLiveSlotBookingsAsync(
        Guid parkingLotId,
        DateTime asOfUtc,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_byLot.GetValueOrDefault(parkingLotId, Array.Empty<LiveSlotBookingSnapshot>()));
}

/// <summary>
/// Configurable test double for Payment gRPC lot revenue metrics.
/// </summary>
public sealed class FakeLotRevenueGateway : ILotRevenueGateway
{
    private readonly Dictionary<Guid, DashboardRevenueDto?> _byLot = new();
    private readonly Dictionary<Guid, LotRevenueReportDto?> _reportsByLot = new();

    public void SetRevenue(Guid lotId, DashboardRevenueDto? revenue) =>
        _byLot[lotId] = revenue;

    public void SetRevenueReport(Guid lotId, LotRevenueReportDto? report) =>
        _reportsByLot[lotId] = report;

    public void Clear()
    {
        _byLot.Clear();
        _reportsByLot.Clear();
    }

    public Task<DashboardRevenueDto?> GetLotRevenueAsync(
        Guid parkingLotId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        int recentLimit = 25,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_byLot.GetValueOrDefault(parkingLotId));

    public Task<LotRevenueReportDto?> GetLotRevenueReportAsync(
        Guid parkingLotId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_reportsByLot.GetValueOrDefault(parkingLotId));
}
