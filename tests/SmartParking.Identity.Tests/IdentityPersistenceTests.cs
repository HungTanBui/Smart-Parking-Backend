using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Persistence;
using SmartParking.Identity.Persistence.Repositories;
using SmartParking.Identity.Persistence.Repositories.BaseRepository;

namespace SmartParking.Identity.Tests;

public class IdentityPersistenceTests : IDisposable
{
    private readonly string _dbName;
    private readonly string _connectionString;
    private readonly DbContextOptions<IdentityDbContext> _options;

    public IdentityPersistenceTests()
    {
        _dbName = $"Test_IdentityDb_{Guid.NewGuid():N}";
        _connectionString = $"Server=(localdb)\\MSSQLLocalDB;Database={_dbName};Trusted_Connection=True;MultipleActiveResultSets=true";
        _options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseSqlServer(_connectionString)
            .Options;

        using var context = new IdentityDbContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        try
        {
            using var context = new IdentityDbContext(_options);
            context.Database.EnsureDeleted();
        }
        catch
        {
            // Ignore teardown errors
        }
    }

    [Fact]
    public async Task UserRepository_And_UnitOfWork_ShouldPerformAllQueries()
    {
        using var context = new IdentityDbContext(_options);
        var userRepo = new UserRepository(context);
        var roleRepo = new RoleRepository(context);
        var uow = new UnitOfWork(context, userRepo, roleRepo);

        // Check property getters of UnitOfWork
        Assert.NotNull(uow.UserRepository);
        Assert.NotNull(uow.RoleRepository);
        Assert.False(uow.HasActiveTransaction);

        // 1. Add User (roles 1-4 are already seeded by EF Core)
        var user = User.Create("user@example.com", "HashedPass123", "User One", "0901234567", Roles.UserId);
        user.LinkGoogle("google-sub-123");
        user.LinkVneid("vneid-sub-123");
        await userRepo.AddAsync(user);
        await uow.SaveChangesAsync();

        // 2. Lookups: GetByIdAsync, GetByEmailAsync, GetByGoogleSubjectAsync, GetByVneidSubjectAsync, GetByPhoneNumberAsync
        var byId = await userRepo.GetByIdAsync(user.UserId);
        Assert.NotNull(byId);
        Assert.Equal("user@example.com", byId.Email);

        var byEmail = await userRepo.GetByEmailAsync(" USER@EXAMPLE.COM ");
        Assert.NotNull(byEmail);

        var byGoogle = await userRepo.GetByGoogleSubjectAsync("google-sub-123");
        Assert.NotNull(byGoogle);

        var byVneid = await userRepo.GetByVneidSubjectAsync("vneid-sub-123");
        Assert.NotNull(byVneid);

        var byPhone = await userRepo.GetByPhoneNumberAsync("0901234567");
        Assert.NotNull(byPhone);

        // 3. ExistsByEmailAsync
        Assert.True(await userRepo.ExistsByEmailAsync("user@example.com"));
        Assert.False(await userRepo.ExistsByEmailAsync("notfound@example.com"));

        // 4. GetAllAsync
        var all = await userRepo.GetAllAsync();
        Assert.Single(all);

        // 5. GetByRoleNameAsync
        var byRole = await userRepo.GetByRoleNameAsync("User", isActiveOnly: true);
        Assert.Single(byRole);
        var byRoleInactive = await userRepo.GetByRoleNameAsync("User", isActiveOnly: false);
        Assert.Empty(byRoleInactive);

        // 5b. GetStaffUsersAsync filters by Staff role in SQL
        var staffUser = User.Create("staff@example.com", "HashedPass123", "Staff One", "0909998887", Roles.StaffId);
        await userRepo.AddAsync(staffUser);
        await uow.SaveChangesAsync();
        var staffOnly = await userRepo.GetStaffUsersAsync();
        Assert.Single(staffOnly);
        Assert.Equal(staffUser.UserId, staffOnly[0].UserId);
        userRepo.Delete(staffUser);
        await uow.SaveChangesAsync();

        // 6. GetPagedAsync with search, role and status filters
        var paged1 = await userRepo.GetPagedAsync(1, 10, search: "User", role: "User", status: "active");
        Assert.Equal(1, paged1.TotalCount);
        Assert.Single(paged1.Items);

        var paged2 = await userRepo.GetPagedAsync(0, 0, search: null, role: "all", status: "all");
        Assert.Equal(1, paged2.TotalCount);

        var pagedInactive = await userRepo.GetPagedAsync(1, 10, search: null, role: null, status: "inactive");
        Assert.Empty(pagedInactive.Items);

        // 7. GetStatsAsync
        var stats = await userRepo.GetStatsAsync();
        Assert.Equal(1, stats.TotalUsers);
        Assert.Equal(1, stats.ActiveUsers);
        Assert.Equal(0, stats.InactiveUsers);

        // 8. DeleteUnverifiedExpiredUsersAsync
        var deletedCount = await userRepo.DeleteUnverifiedExpiredUsersAsync(DateTime.UtcNow.AddHours(1));
        // user has vneidSubject so won't be deleted
        Assert.Equal(0, deletedCount);

        // 9. Update & Delete
        user.UpdateProfile("User One Updated", "0909999999");
        userRepo.Update(user);
        await uow.SaveChangesAsync();

        var updated = await userRepo.GetByIdAsync(user.UserId);
        Assert.Equal("User One Updated", updated!.FullName);

        userRepo.Delete(user);
        await uow.SaveChangesAsync();
        Assert.Null(await userRepo.GetByIdAsync(user.UserId));
    }

    [Fact]
    public async Task RoleRepository_ShouldPerformAllQueries()
    {
        using var context = new IdentityDbContext(_options);
        var roleRepo = new RoleRepository(context);

        var role = Role.Create("CustomRole", "Custom role description", 99);
        await roleRepo.AddAsync(role);
        await roleRepo.SaveChangesAsync();

        var byId = await roleRepo.GetByIdAsync(99);
        Assert.NotNull(byId);

        var byName = await roleRepo.GetByNameAsync("CustomRole");
        Assert.NotNull(byName);

        var all = await roleRepo.GetAllAsync();
        Assert.NotEmpty(all);

        role.Update("CustomRole", "Updated description");
        roleRepo.Update(role);
        await roleRepo.SaveChangesAsync();

        roleRepo.Delete(role);
        await roleRepo.SaveChangesAsync();
    }

    [Fact]
    public async Task UnitOfWork_Transactions_ShouldCommitAndRollback()
    {
        using var context = new IdentityDbContext(_options);
        var userRepo = new UserRepository(context);
        var roleRepo = new RoleRepository(context);
        var uow = new UnitOfWork(context, userRepo, roleRepo);

        // 1. Transaction Commit
        await uow.BeginTransactionAsync();
        Assert.True(uow.HasActiveTransaction);

        // Re-entrant BeginTransactionAsync does nothing
        await uow.BeginTransactionAsync();

        var user = User.Create("commit@example.com", "pass", "Commit User", null, Roles.ManagerId);
        await userRepo.AddAsync(user);
        await uow.CommitTransactionAsync();
        Assert.False(uow.HasActiveTransaction);

        Assert.NotNull(await userRepo.GetByEmailAsync("commit@example.com"));

        // 2. Transaction Rollback
        await uow.BeginTransactionAsync();
        var userRollback = User.Create("rollback@example.com", "pass", "Rollback User", null, Roles.ManagerId);
        await userRepo.AddAsync(userRollback);
        await uow.SaveChangesAsync();

        await uow.RollbackTransactionAsync();
        Assert.False(uow.HasActiveTransaction);

        Assert.Null(await userRepo.GetByEmailAsync("rollback@example.com"));

        // Commit when no active transaction
        await uow.CommitTransactionAsync();

        // Rollback when no active transaction
        await uow.RollbackTransactionAsync();

        // UnitOfWork lazy property initialization with null repos
        var uowLazy = new UnitOfWork(context, null!, null!);
        Assert.NotNull(uowLazy.UserRepository);
        Assert.NotNull(uowLazy.RoleRepository);
    }

    [Fact]
    public async Task GenericRepository_ShouldSupportStandardOperations()
    {
        using var context = new IdentityDbContext(_options);
        var genericRepo = new GenericRepository<Role>(context);

        var initialCount = await genericRepo.Query().CountAsync();

        var r1 = Role.Create("RoleA", "DescA", 101);
        var r2 = Role.Create("RoleB", "DescB", 102);

        await genericRepo.AddRangeAsync(new List<Role> { r1, r2 });
        await context.SaveChangesAsync();

        Assert.Equal(initialCount + 2, await genericRepo.Query().CountAsync());
        Assert.Equal(initialCount + 2, await genericRepo.QueryIncludingDeleted().CountAsync());

        // Test single AddAsync and Update
        var r3 = Role.Create("RoleC", "DescC", 103);
        await genericRepo.AddAsync(r3);
        await context.SaveChangesAsync();

        r3.Update("RoleC_Updated", "Updated Desc");
        genericRepo.Update(r3);
        await context.SaveChangesAsync();

        genericRepo.Remove(r2);
        genericRepo.Remove(r3);
        await context.SaveChangesAsync();
        Assert.Equal(initialCount + 1, await genericRepo.Query().CountAsync());
    }

    /// <summary>
    /// Verifies that soft-deleting a user clears Google and VNeID subjects, excludes the deleted user
    /// from external login lookups, and permits a new user to register or link with the same subjects.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task SoftDelete_ClearsExternalSubjects_AndAllowsReRegistrationWithSameGoogleAndVneid()
    {
        const string googleSub = "google-reusable-sub";
        const string vneidSub = "vneid-reusable-sub";

        using (var db = new IdentityDbContext(_options))
        {
            var userRepo = new UserRepository(db);
            var original = User.CreateFromGoogle("first@example.com", "First User", null, googleSub, Roles.UserId);
            original.LinkVneid(vneidSub);
            await userRepo.AddAsync(original);
            await userRepo.SaveChangesAsync();

            original.SoftDelete();
            userRepo.Update(original);
            await userRepo.SaveChangesAsync();
        }

        using (var db = new IdentityDbContext(_options))
        {
            var userRepo = new UserRepository(db);
            Assert.Null(await userRepo.GetByGoogleSubjectAsync(googleSub));
            Assert.Null(await userRepo.GetByVneidSubjectAsync(vneidSub));

            var replacement = User.CreateFromGoogle("second@example.com", "Second User", null, googleSub, Roles.UserId);
            replacement.LinkVneid(vneidSub);
            await userRepo.AddAsync(replacement);
            await userRepo.SaveChangesAsync();

            var loadedGoogle = await userRepo.GetByGoogleSubjectAsync(googleSub);
            var loadedVneid = await userRepo.GetByVneidSubjectAsync(vneidSub);
            Assert.NotNull(loadedGoogle);
            Assert.NotNull(loadedVneid);
            Assert.Equal(replacement.UserId, loadedGoogle!.UserId);
            Assert.Equal(replacement.UserId, loadedVneid!.UserId);
        }
    }
}
