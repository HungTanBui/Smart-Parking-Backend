using Microsoft.EntityFrameworkCore;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Persistence.Context;
using SmartParking.Notification.Persistence.Repositories;

namespace SmartParking.Notification.Tests.Persistence;

public class NotificationRepositoryEdgeCaseTests : IAsyncLifetime
{
    private readonly string _connection = @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Notification_EdgeCaseTests_" + Guid.NewGuid().ToString("N") + ";Trusted_Connection=True;TrustServerCertificate=true;";
    private static readonly DateTime Now = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Creates a context for the isolated test database.</summary>
    /// <returns>The context.</returns>
    private NotificationDbContext Context() => new(new DbContextOptionsBuilder<NotificationDbContext>().UseSqlServer(_connection).Options);

    /// <summary>Creates the isolated schema.</summary>
    /// <returns>The setup task.</returns>
    public async Task InitializeAsync() { await using var db = Context(); await db.Database.EnsureCreatedAsync(); }

    /// <summary>Removes the isolated schema.</summary>
    /// <returns>The cleanup task.</returns>
    public async Task DisposeAsync() { await using var db = Context(); await db.Database.EnsureDeletedAsync(); }

    /// <summary>Checks deduplication, owner isolation, ordering, pagination and bulk read state in SQL.</summary>
    /// <returns>The repository assertion task.</returns>
    [Fact]
    public async Task Repository_Notifications_EnforcesDedupOwnershipAndReadState()
    {
        await using var db = Context(); var repo = new NotificationRepository(db);
        var user = Guid.NewGuid(); var other = Guid.NewGuid();
        var first = UserNotification.Create(user, NotificationCategory.Booking, "first", "body", null, null, "one", EmailDeliveryStatus.Pending, Now);
        var second = UserNotification.Create(user, NotificationCategory.Booking, "second", "body", null, null, "two", EmailDeliveryStatus.Sent, Now.AddMinutes(1));
        var foreign = UserNotification.Create(other, NotificationCategory.Booking, "other", "body", null, null, "one", EmailDeliveryStatus.Pending, Now.AddMinutes(2));
        (await repo.TryInsertAsync(first)).Should().BeTrue();
        (await repo.TryInsertAsync(second)).Should().BeTrue();
        (await repo.TryInsertAsync(foreign)).Should().BeTrue();
        var duplicate = UserNotification.Create(user, NotificationCategory.Booking, "duplicate", "body", null, null, "one", EmailDeliveryStatus.Pending, Now);
        (await repo.TryInsertAsync(duplicate)).Should().BeFalse();
        db.Entry(duplicate).State.Should().Be(EntityState.Detached);
        (await repo.GetByDedupKeyAsync(user, "one"))!.Id.Should().Be(first.Id);
        (await repo.GetByDedupKeyAsync(user, "missing")).Should().BeNull();
        (await repo.GetByIdAsync(second.Id))!.Id.Should().Be(second.Id);
        (await repo.GetForUserAsync(first.Id, user))!.Id.Should().Be(first.Id);
        (await repo.GetForUserAsync(first.Id, other)).Should().BeNull();
        var page = await repo.GetPageAsync(user, false, 1, 1);
        page.TotalCount.Should().Be(2); page.Items.Select(n => n.Id).Should().Equal(second.Id);
        (await repo.GetPageAsync(user, true, 2, 1)).Items.Select(n => n.Id).Should().Equal(first.Id);
        (await repo.CountUnreadAsync(user)).Should().Be(2);
        (await repo.MarkAllReadAsync(user, Now.AddHours(1))).Should().Be(2);
        (await repo.MarkAllReadAsync(user, Now.AddHours(2))).Should().Be(0);
        db.ChangeTracker.Clear();
        (await repo.GetForUserAsync(first.Id, user))!.ReadAt.Should().Be(Now.AddHours(1));
        (await repo.GetPageAsync(user, true, 1, 10)).TotalCount.Should().Be(0);
        (await repo.CountUnreadAsync(other)).Should().Be(1);
        (await repo.GetPendingEmailIdsAsync(1)).Should().Equal(first.Id);
        (await repo.DeleteCreatedBeforeAsync(Now.AddMinutes(1))).Should().Be(1);
        (await repo.GetByIdAsync(first.Id)).Should().BeNull();
    }

    /// <summary>Checks preferences are inserted, saved and updated through the unit of work.</summary>
    /// <returns>The repository assertion task.</returns>
    [Fact]
    public async Task Preference_SaveAndUpdate_PersistsChannelChoice()
    {
        await using var db = Context(); var repo = new NotificationRepository(db); var uow = new UnitOfWork(db);
        var user = Guid.NewGuid();
        (await repo.GetPreferenceAsync(user)).Should().BeNull();
        repo.AddPreference(NotificationPreference.Create(user, false, Now));
        (await uow.SaveChangesAsync()).Should().Be(1);
        db.ChangeTracker.Clear();
        var preference = await repo.GetPreferenceAsync(user);
        preference!.EmailEnabled.Should().BeFalse();
        preference.Update(true, Now.AddDays(1));
        (await uow.SaveChangesAsync()).Should().Be(1);
        db.ChangeTracker.Clear();
        (await repo.GetPreferenceAsync(user))!.EmailEnabled.Should().BeTrue();
    }
}
