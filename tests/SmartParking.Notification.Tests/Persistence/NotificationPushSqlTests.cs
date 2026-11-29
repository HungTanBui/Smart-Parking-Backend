using Microsoft.EntityFrameworkCore;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Persistence.Context;
using SmartParking.Notification.Persistence.Repositories;

namespace SmartParking.Notification.Tests.Persistence;

/// <summary>
/// Verifies EF Core migrations, push device queries, unique (UserId, TokenHash), and push notification columns against SQL Server LocalDB.
/// </summary>
public class NotificationPushSqlTests : IAsyncLifetime
{
    private readonly string _connection =
        @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Notification_PushTests_" + Guid.NewGuid().ToString("N") + ";Trusted_Connection=True;TrustServerCertificate=true;Pooling=false;";

    private static readonly DateTime Now = new(2026, 11, 29, 6, 0, 0, DateTimeKind.Utc);

    private NotificationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<NotificationDbContext>().UseSqlServer(_connection).Options);

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task PushDevicesAndPendingPushIds_PersistAndQueryCorrectlyInSql()
    {
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();

        await using (var db = NewContext())
        {
            var repo = new NotificationRepository(db);
            var uow = new UnitOfWork(db);

            // Notifications with PushStatus & Priority
            var nOld = UserNotification.Create(alice, NotificationCategory.Booking, "old", "b", null, null, "k1", EmailDeliveryStatus.NotRequested, Now.AddHours(-1), PushDeliveryStatus.Pending, NotificationPriority.High);
            var nNew = UserNotification.Create(alice, NotificationCategory.Session, "new", "b", null, null, "k2", EmailDeliveryStatus.NotRequested, Now, PushDeliveryStatus.Pending, NotificationPriority.Normal);
            var nSent = UserNotification.Create(alice, NotificationCategory.Payment, "sent", "b", null, null, "k3", EmailDeliveryStatus.NotRequested, Now.AddHours(-2), PushDeliveryStatus.Sent, NotificationPriority.Normal);
            await repo.TryInsertAsync(nOld);
            await repo.TryInsertAsync(nNew);
            await repo.TryInsertAsync(nSent);

            var pending = await repo.GetPendingPushIdsAsync(10);
            pending.Should().Equal(nOld.Id, nNew.Id);

            // Preference PushEnabled null-preserving update
            var pref = NotificationPreference.Create(alice, emailEnabled: true, Now, pushEnabled: false);
            repo.AddPreference(pref);
            await uow.SaveChangesAsync();
            pref.Update(emailEnabled: false, Now.AddMinutes(5), pushEnabled: null);
            await uow.SaveChangesAsync();

            // Push devices
            var d1 = UserPushDevice.Create(alice, PushPlatform.WebPush, "https://fcm.googleapis.com/fcm/send/1", "p1", "a1", "Chrome", Now);
            var d2 = UserPushDevice.Create(alice, PushPlatform.Fcm, "fcm-token-2", null, null, "Android", Now.AddMinutes(1));
            d2.Deactivate(Now.AddMinutes(2));
            var dBob = UserPushDevice.Create(bob, PushPlatform.WebPush, "https://fcm.googleapis.com/fcm/send/1", "p2", "a2", "Firefox", Now);

            repo.AddPushDevice(d1);
            repo.AddPushDevice(d2);
            repo.AddPushDevice(dBob);
            await uow.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new NotificationRepository(db);

            var pref = await repo.GetPreferenceAsync(alice);
            pref!.EmailEnabled.Should().BeFalse();
            pref.PushEnabled.Should().BeFalse();

            var active = await repo.GetActivePushDevicesAsync(alice);
            active.Should().ContainSingle().Which.EndpointOrToken.Should().Be("https://fcm.googleapis.com/fcm/send/1");

            var all = await repo.GetPushDevicesByUserAsync(alice);
            all.Should().HaveCount(2);

            var byHash = await repo.FindPushDeviceByHashAsync(alice, UserPushDevice.ComputeHash("https://fcm.googleapis.com/fcm/send/1"));
            byHash.Should().NotBeNull();

            var own = await repo.GetPushDeviceAsync(byHash!.Id, alice);
            own.Should().NotBeNull();
            (await repo.GetPushDeviceAsync(byHash.Id, bob)).Should().BeNull();

            // Unique (UserId, TokenHash) enforced in SQL
            var duplicate = UserPushDevice.Create(alice, PushPlatform.WebPush, "https://fcm.googleapis.com/fcm/send/1", "p3", "a3", null, Now);
            repo.AddPushDevice(duplicate);
            var act = () => db.SaveChangesAsync();
            await act.Should().ThrowAsync<DbUpdateException>();
        }
    }
}
