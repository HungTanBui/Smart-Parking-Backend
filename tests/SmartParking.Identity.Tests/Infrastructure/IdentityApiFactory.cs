using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SmartParking.Identity.API.Controllers;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Application.Interfaces.Mail;
using SmartParking.Identity.Infrastructure.Authentication;
using SmartParking.Identity.Infrastructure.BackgroundServices;
using SmartParking.Identity.Persistence;
using SmartParking.Identity.Persistence.Seed;
using StackExchange.Redis;

namespace SmartParking.Identity.Tests.Infrastructure;

/// <summary>
/// Hosts the real Identity.API in memory against an isolated test database (LocalDB)
/// and Redis logical database 15, so the running dev system is never touched.
/// </summary>
public class IdentityApiFactory : WebApplicationFactory<AuthController>, IAsyncLifetime
{
    public const string TestDatabaseName = "SmartParking_Identity_Tests";
    public const int TestRedisDatabase = 15;

    public static readonly string TestConnectionString =
        $@"Server=(localdb)\MSSQLLocalDB;Database={TestDatabaseName};Trusted_Connection=True;TrustServerCertificate=true;MultipleActiveResultSets=true";

    private static readonly string RedisConnectionString =
        $"localhost:6379,abortConnect=false,allowAdmin=true,connectTimeout=1000,syncTimeout=2000,defaultDatabase={TestRedisDatabase}";

    public FakeGoogleTokenValidator Google { get; } = new();
    public FakeEmailService Email { get; } = new();

    /// <summary>When true, the real GoogleTokenValidator is used with <see cref="GoogleClientId"/>.</summary>
    public bool UseRealGoogleValidator { get; init; }
    public string GoogleClientId { get; init; } = string.Empty;

    public bool RedisConnected { get; private set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // Own signing key: do not depend on a .env file or on another test having loaded one first.
        builder.UseSetting("JwtSettings:Secret", "identity-tests-signing-key-not-a-real-secret-0123456789");

        builder.ConfigureTestServices(services =>
        {
            // Database: drop the app's registration (which points at the .env DB) and use the test DB
            RemoveAll(services, typeof(DbContextOptions<IdentityDbContext>));
            RemoveAll(services, typeof(IDbContextOptionsConfiguration<IdentityDbContext>));
            services.AddDbContext<IdentityDbContext>(options =>
                options.UseSqlServer(
                    TestConnectionString,
                    b => b.MigrationsAssembly(typeof(IdentityDbContext).Assembly.FullName)));

            // Redis: separate logical database so dev sessions are untouched
            RemoveAll(services, typeof(IConnectionMultiplexer));
            services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(RedisConnectionString));
            RemoveAll(services, typeof(IUserSessionService));
            services.AddSingleton<IUserSessionService, TestUserSessionService>();

            // Mail: capture OTP codes
            RemoveAll(services, typeof(IEmailService));
            services.AddSingleton<IEmailService>(Email);

            // Google
            if (UseRealGoogleValidator)
            {
                RemoveAll(services, typeof(IOptions<GoogleSettings>));
                services.AddSingleton<IOptions<GoogleSettings>>(Options.Create(new GoogleSettings { ClientId = GoogleClientId }));
            }
            else
            {
                RemoveAll(services, typeof(IGoogleTokenValidator));
                services.AddSingleton<IGoogleTokenValidator>(Google);
            }

            // No background cleanup deleting test users
            var cleanup = services.Where(d => d.ImplementationType == typeof(UnverifiedUserCleanupBackgroundService)).ToList();
            foreach (var d in cleanup) services.Remove(d);
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        // Safety guard: never reset anything but the dedicated test database
        var databaseName = db.Database.GetDbConnection().Database;
        if (databaseName != TestDatabaseName)
        {
            throw new InvalidOperationException($"Refusing to reset database '{databaseName}'. Tests must use '{TestDatabaseName}'.");
        }

        if (!UseRealGoogleValidator)
        {
            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();
            await IdentityDataSeeder.SeedAsync(
                db,
                scope.ServiceProvider.GetRequiredService<IConfiguration>(),
                scope.ServiceProvider.GetRequiredService<IPasswordHasher>());
        }

        var redis = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>();
        RedisConnected = redis.IsConnected;
        if (RedisConnected && !UseRealGoogleValidator)
        {
            foreach (var endpoint in redis.GetEndPoints())
            {
                await redis.GetServer(endpoint).FlushDatabaseAsync(TestRedisDatabase);
            }
        }
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    public async Task<T> WithDbAsync<T>(Func<IdentityDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await action(db);
    }

    public async Task WithDbAsync(Func<IdentityDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await action(db);
    }

    public IDatabase? RedisDb()
    {
        var redis = Services.GetRequiredService<IConnectionMultiplexer>();
        return redis.IsConnected ? redis.GetDatabase(TestRedisDatabase) : null;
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
public class IdentityApiCollection : ICollectionFixture<IdentityApiFactory>
{
    public const string Name = "Identity API";
}
