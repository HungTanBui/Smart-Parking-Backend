using Microsoft.EntityFrameworkCore;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Persistence.Context;
using SmartParking.Notification.Persistence.Repositories;

namespace SmartParking.Notification.Tests.Persistence;

public class NotificationTrackingEdgeCaseTests
{
    /// <summary>Checks inserts track the notification and delegate saving with the caller token without requiring SQL.</summary>
    /// <param name="fails">Whether the unit of work fails for a reason other than duplicate keys.</param>
    /// <returns>The tracking assertion task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TryInsert_SaveOutcome_TracksEntityAndPropagatesNonDuplicateFailure(bool fails)
    {
        var options = new DbContextOptionsBuilder<NotificationDbContext>().UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True").Options;
        var context = new Mock<NotificationDbContext>(options) { CallBase = true };
        using var db = context.Object; using var cts = new CancellationTokenSource();
        var save = context.Setup(c => c.SaveChangesAsync(cts.Token));
        if (fails) save.ThrowsAsync(new DbUpdateException("write failed")); else save.ReturnsAsync(1);
        var notification = UserNotification.Create(Guid.NewGuid(), NotificationCategory.Booking, "title", "body", null, null, "key", EmailDeliveryStatus.Pending, DateTime.UtcNow);
        var repo = new NotificationRepository(db);
        var act = () => repo.TryInsertAsync(notification, cts.Token);
        if (fails) await act.Should().ThrowAsync<DbUpdateException>(); else (await act()).Should().BeTrue();
        db.Entry(notification).State.Should().Be(EntityState.Added);
        context.Verify(c => c.SaveChangesAsync(cts.Token), Times.Once);
        var preference = NotificationPreference.Create(notification.UserId, false, DateTime.UtcNow);
        repo.AddPreference(preference);
        db.Entry(preference).State.Should().Be(EntityState.Added); preference.EmailEnabled.Should().BeFalse();
    }
}
