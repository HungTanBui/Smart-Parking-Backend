using Microsoft.EntityFrameworkCore;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Persistence.Context;
using SmartParking.Notification.Persistence.Repositories;

namespace SmartParking.Notification.Tests.Persistence;

/// <summary>
/// Runs the retention delete and the Pending re-queue query against a real SQL Server (LocalDB),
/// so the string-stored enum and the strict cutoff are checked as SQL, not as LINQ to Objects.
/// </summary>
public class NotificationRepositorySqlTests : IAsyncLifetime
{
    private const string ConnectionString =
        @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Notification_RepositoryTests;Trusted_Connection=True;TrustServerCertificate=true;";

    private static readonly DateTime Now = new(2026, 11, 6, 3, 0, 0, DateTimeKind.Utc);

    private static NotificationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<NotificationDbContext>().UseSqlServer(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    private static async Task<UserNotification> Insert(EmailDeliveryStatus status, DateTime createdAt)
    {
        await using var db = NewContext();
        var n = UserNotification.Create(Guid.NewGuid(), NotificationCategory.Booking, "t", "b", null, null, Guid.NewGuid().ToString(), status, createdAt);
        db.Notifications.Add(n);
        await db.SaveChangesAsync();
        return n;
    }

    [Fact]
    public async Task DeleteCreatedBefore_And_GetPendingEmailIds_ShouldMatchInSql()
    {
        // Arrange
        var cutoff = Now.AddDays(-90);
        await Insert(EmailDeliveryStatus.Pending, cutoff.AddSeconds(-1));
        var atCutoff = await Insert(EmailDeliveryStatus.Sent, cutoff);
        var pendingNew = await Insert(EmailDeliveryStatus.Pending, Now);
        var pendingOld = await Insert(EmailDeliveryStatus.Pending, Now.AddHours(-1));

        // Act
        await using var db = NewContext();
        var repo = new NotificationRepository(db);
        var deleted = await repo.DeleteCreatedBeforeAsync(cutoff);
        var pending = await repo.GetPendingEmailIdsAsync(10);
        var bounded = await repo.GetPendingEmailIdsAsync(1);

        // Assert
        deleted.Should().Be(1);
        (await db.Notifications.Select(x => x.Id).ToListAsync()).Should().BeEquivalentTo([atCutoff.Id, pendingNew.Id, pendingOld.Id]);
        pending.Should().Equal(pendingOld.Id, pendingNew.Id);
        bounded.Should().Equal(pendingOld.Id);
    }
}
