using Microsoft.EntityFrameworkCore;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Persistence.Context;
using SmartParking.Notification.Persistence.Repositories;

namespace SmartParking.Notification.Tests.Persistence;

public class NotificationTrackingEdgeCaseTests
{
    private static Mock<NotificationDbContext> CreateContext()
    {
        var options = new DbContextOptionsBuilder<NotificationDbContext>().UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True").Options;
        return new Mock<NotificationDbContext>(options) { CallBase = true };
    }

    private static UserNotification CreateNotification() =>
        UserNotification.Create(Guid.NewGuid(), NotificationCategory.Booking, "title", "body", null, null, "key", EmailDeliveryStatus.Pending, DateTime.UtcNow);

    /// <summary>Checks a successful insert adds the notification and saves with the caller token.</summary>
    /// <returns>The assertion task.</returns>
    [Fact]
    public async Task TryInsert_WhenSaveSucceeds_ReturnsTrueAndSavesWithCallerToken()
    {
        var context = CreateContext();
        using var db = context.Object;
        using var cts = new CancellationTokenSource();
        context.Setup(c => c.SaveChangesAsync(cts.Token)).ReturnsAsync(1);
        var notification = CreateNotification();
        var repo = new NotificationRepository(db);

        (await repo.TryInsertAsync(notification, cts.Token)).Should().BeTrue();

        context.Verify(c => c.SaveChangesAsync(cts.Token), Times.Once);
    }

    /// <summary>Checks a save failure that is not a duplicate key reaches the caller and leaves the entity pending.</summary>
    /// <returns>The assertion task.</returns>
    [Fact]
    public async Task TryInsert_WhenSaveFailsForAnotherReason_PropagatesAndKeepsEntityAdded()
    {
        var context = CreateContext();
        using var db = context.Object;
        using var cts = new CancellationTokenSource();
        context.Setup(c => c.SaveChangesAsync(cts.Token)).ThrowsAsync(new DbUpdateException("write failed"));
        var notification = CreateNotification();
        var repo = new NotificationRepository(db);

        await repo.Invoking(r => r.TryInsertAsync(notification, cts.Token)).Should().ThrowAsync<DbUpdateException>();

        db.Entry(notification).State.Should().Be(EntityState.Added);
        context.Verify(c => c.SaveChangesAsync(cts.Token), Times.Once);
    }
}
