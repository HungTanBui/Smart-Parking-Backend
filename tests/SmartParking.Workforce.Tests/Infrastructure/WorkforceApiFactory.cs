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
using SmartParking.Workforce.Application.Features.StaffAttendance;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Infrastructure.Face;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>
/// Runs the Workforce API in memory against a dedicated LocalDB test database, with the other services faked
/// (Parking lots and lot staff, Identity names, Vision face checks, Redis sessions).
/// </summary>
public class WorkforceApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>Name of the dedicated test database.</summary>
    public static readonly string TestDatabaseName = ResolveTestDatabaseName();

    /// <summary>Connection string of the test database.</summary>
    public static readonly string TestConnectionString =
        $@"Server=(localdb)\MSSQLLocalDB;Database={TestDatabaseName};Trusted_Connection=True;TrustServerCertificate=true;MultipleActiveResultSets=true";

    /// <summary>Test key for the face template protector (base64 of 32 bytes, not a real secret).</summary>
    public const string FaceTemplateTestKey = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=";

    /// <summary>Signed-in sessions.</summary>
    public FakeSessionStore Sessions { get; } = new();

    /// <summary>Parking service stand-in: lots, managers, staff on duty.</summary>
    public FakeParkingLotGateway Lots { get; } = new();

    /// <summary>Staff names (Identity stand-in).</summary>
    public FakeStaffDirectory StaffDirectory { get; } = new();

    /// <summary>Test clock.</summary>
    public FakeTimeProvider Clock { get; } = new();

    /// <summary>Face verification stand-in.</summary>
    public FakeFaceVerifier FaceVerifier { get; } = new();

    /// <summary>Vision service stand-in.</summary>
    public FakeVisionFaceClient VisionFace { get; } = new();

    /// <summary>Notification service stand-in.</summary>
    public FakeNotificationSender Notifications { get; } = new();

    /// <summary>Attendance settings; the geofence is on in tests (off by default) and a test may switch it off.</summary>
    public AttendanceSettings Attendance { get; set; } = new(GeofenceEnabled: true);

    /// <summary>
    /// Replaces the external dependencies with test doubles and points the app at the test database.
    /// </summary>
    /// <param name="builder">The web host builder.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("DemoData:Enabled", "false");
        builder.UseSetting("JwtSettings:Secret", "workforce-tests-signing-key-not-a-real-secret-0123456789");

        builder.ConfigureTestServices(services =>
        {
            RemoveAll(services, typeof(DbContextOptions<WorkforceDbContext>));
            RemoveAll(services, typeof(IDbContextOptionsConfiguration<WorkforceDbContext>));
            services.AddDbContext<WorkforceDbContext>(options =>
                options.UseSqlServer(TestConnectionString, b => b.MigrationsAssembly(typeof(WorkforceDbContext).Assembly.FullName))
                    .AddInterceptors(new Shifts.ShiftTestData.MissingPositionsInterceptor()));

            RemoveAll(services, typeof(AttendanceSettings));
            services.AddTransient(_ => Attendance);

            RemoveAll(services, typeof(ISessionValidator));
            services.AddSingleton<ISessionValidator>(Sessions);
            services.PostConfigure<SessionValidationOptions>(o => o.AllowWhenRedisUnavailable = false);

            RemoveAll(services, typeof(IParkingLotGateway));
            services.AddSingleton<IParkingLotGateway>(Lots);

            RemoveAll(services, typeof(IStaffDirectory));
            services.AddSingleton<IStaffDirectory>(StaffDirectory);

            RemoveAll(services, typeof(INotificationSender));
            services.AddSingleton<INotificationSender>(Notifications);

            RemoveAll(services, typeof(TimeProvider));
            services.AddSingleton<TimeProvider>(Clock);

            RemoveAll(services, typeof(IFaceVerifier));
            services.AddSingleton<IFaceVerifier>(FaceVerifier);
            RemoveAll(services, typeof(IVisionFaceClient));
            services.AddSingleton<IVisionFaceClient>(VisionFace);
            RemoveAll(services, typeof(IFaceTemplateProtector));
            services.AddSingleton<IFaceTemplateProtector>(new AesGcmFaceTemplateProtector(
                Microsoft.Extensions.Options.Options.Create(new FaceTemplateOptions { EncryptionKey = FaceTemplateTestKey })));
        });
    }

    /// <summary>
    /// Recreates the test database once per test run, with the payroll defaults.
    /// </summary>
    /// <returns>A task that completes when the database is ready.</returns>
    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WorkforceDbContext>();

        // Safety guard: never reset anything but the dedicated test database
        var databaseName = db.Database.GetDbConnection().Database;
        if (databaseName != TestDatabaseName)
        {
            throw new InvalidOperationException($"Refusing to use database '{databaseName}'. Tests must use '{TestDatabaseName}'.");
        }

        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        // The app seeded these at startup, before the database was recreated
        await SmartParking.Workforce.Persistence.Seed.PayrollSeeder.SeedDefaultsAsync(db, DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Nothing to clean up (the database is recreated on the next run).
    /// </summary>
    /// <returns>A completed task.</returns>
    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    /// <summary>
    /// Issues an access token like Identity does.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="sessionId">The session id.</param>
    /// <param name="role">The role claim.</param>
    /// <returns>A signed JWT.</returns>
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

    /// <summary>
    /// Runs an action on a fresh database context.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">The action.</param>
    /// <returns>The action's result.</returns>
    public async Task<T> WithDbAsync<T>(Func<WorkforceDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WorkforceDbContext>();
        return await action(db);
    }

    /// <summary>
    /// Removes every registration of a service type.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="serviceType">The service type.</param>
    private static void RemoveAll(IServiceCollection services, Type serviceType)
    {
        foreach (var d in services.Where(d => d.ServiceType == serviceType).ToList())
        {
            services.Remove(d);
        }
    }

    /// <summary>
    /// Resolves the dedicated test database name (WORKFORCE_TEST_DB may point a parallel run elsewhere).
    /// </summary>
    /// <returns>The safe test database name.</returns>
    private static string ResolveTestDatabaseName()
    {
        var configuredName = Environment.GetEnvironmentVariable("WORKFORCE_TEST_DB");
        if (configuredName is null)
        {
            return "SmartParking_Workforce_Tests";
        }

        if (!configuredName.StartsWith("SP_Workforce_Tests", StringComparison.Ordinal) &&
            !string.Equals(configuredName, "SmartParking_Workforce_Tests", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "WORKFORCE_TEST_DB must start with 'SP_Workforce_Tests' or equal 'SmartParking_Workforce_Tests'.");
        }

        return configuredName;
    }
}

/// <summary>Shares one API host and test database across the Workforce API tests.</summary>
[CollectionDefinition(Name)]
public class WorkforceApiCollection : ICollectionFixture<WorkforceApiFactory>
{
    /// <summary>Collection name.</summary>
    public const string Name = "Workforce API";
}

/// <summary>Tests that create and drop their own LocalDB databases; they run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class IsolatedDatabaseCollection
{
    /// <summary>Collection name.</summary>
    public const string Name = "Isolated LocalDB databases";
}
