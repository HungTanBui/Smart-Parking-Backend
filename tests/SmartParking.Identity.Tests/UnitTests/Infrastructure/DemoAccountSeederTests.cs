using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Persistence;
using SmartParking.Identity.Persistence.Seed;
using SmartParking.Shared.Contracts.Seed;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

/// <summary>The demo seeder on a throwaway LocalDB database.</summary>
public class DemoAccountSeederTests : IDisposable
{
    private readonly DbContextOptions<IdentityDbContext> _options;

    /// <summary>
    /// Creates an empty throwaway LocalDB database for one test.
    /// </summary>
    public DemoAccountSeederTests()
    {
        var connection = $"Server=(localdb)\\MSSQLLocalDB;Database=Test_DemoSeed_{Guid.NewGuid():N};Trusted_Connection=True";
        _options = new DbContextOptionsBuilder<IdentityDbContext>().UseSqlServer(connection).Options;
        using var context = new IdentityDbContext(_options);
        context.Database.EnsureCreated();
    }

    /// <summary>
    /// Drops the throwaway database.
    /// </summary>
    public void Dispose()
    {
        using var context = new IdentityDbContext(_options);
        context.Database.EnsureDeleted();
        GC.SuppressFinalize(this);
    }

    /// <summary>Hashes as "h:" + password so the test can see which password each account got.</summary>
    private sealed class FakeHasher : IPasswordHasher
    {
        /// <summary>
        /// Returns a readable fake hash of the password.
        /// </summary>
        /// <param name="password">The plain password.</param>
        /// <returns>"h:" followed by the password.</returns>
        public string Hash(string password) => "h:" + password;
        /// <summary>
        /// Checks a password against a fake hash.
        /// </summary>
        /// <param name="password">The plain password.</param>
        /// <param name="hash">The fake hash.</param>
        /// <returns>True when the hash belongs to the password.</returns>
        public bool Verify(string password, string hash) => hash == "h:" + password;
    }

    /// <summary>
    /// Without a shared password only the three lot B accounts are created, each with its own password.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task WithoutSharedPassword_SeedsOnlyTheLotBAccountsWithTheirOwnPasswords()
    {
        await using var context = new IdentityDbContext(_options);

        var added = await DemoAccountSeeder.SeedAsync(context, sharedPassword: null, new FakeHasher());

        added.Should().Be(3);
        var users = await context.Users.AsNoTracking().ToDictionaryAsync(u => u.Email, u => u.Password);
        users["manager2@gmail.com"].Should().Be("h:manager123");
        users["staff3@gmail.com"].Should().Be("h:staff123");
        users["staff4@gmail.com"].Should().Be("h:staff123");
        users.Should().NotContainKey(DemoAccounts.Manager.Email);
    }

    /// <summary>
    /// With a shared password all ten accounts are created once, and a second run adds none.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task WithSharedPassword_SeedsEveryAccountOnce()
    {
        var expectedCount = DemoAccounts.Managers.Count + DemoAccounts.AllStaff.Count;

        await using (var context = new IdentityDbContext(_options))
        {
            (await DemoAccountSeeder.SeedAsync(context, "Shared#123", new FakeHasher())).Should().Be(expectedCount);
        }

        await using (var again = new IdentityDbContext(_options))
        {
            (await DemoAccountSeeder.SeedAsync(again, "Shared#123", new FakeHasher())).Should().Be(0);
            (await again.Users.CountAsync()).Should().Be(expectedCount);
            (await again.Users.SingleAsync(u => u.Email == DemoAccounts.Manager.Email)).Password.Should().Be("h:Shared#123");
            (await again.Users.SingleAsync(u => u.Email == DemoAccounts.MultiFloorManager.Email)).Password.Should().Be("h:Shared#123");
            (await again.Users.SingleAsync(u => u.Email == DemoAccounts.MultiFloorStaff.Email)).Password.Should().Be("h:Shared#123");
            (await again.Users.SingleAsync(u => u.Email == DemoAccounts.DiagonalManager.Email)).Password.Should().Be("h:Shared#123");
            (await again.Users.SingleAsync(u => u.Email == DemoAccounts.DiagonalStaff.Email)).Password.Should().Be("h:Shared#123");
        }
    }
}
