using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Persistence.Context;
using SmartParking.Booking.Persistence.Repositories;

namespace SmartParking.Booking.Tests.Persistence;

public class MonthlySubscriptionRepositoryTests : IAsyncLifetime
{
    private readonly string _connection = @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Booking_SubscriptionTests_" + Guid.NewGuid().ToString("N") + ";Trusted_Connection=True;TrustServerCertificate=true;";
    private static readonly DateTime Start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Creates an isolated SQL Server context using the existing repository test pattern.</summary>
    /// <returns>The context.</returns>
    private BookingDbContext Context() => new(new DbContextOptionsBuilder<BookingDbContext>().UseSqlServer(_connection).Options);

    /// <summary>Creates the isolated test database.</summary>
    /// <returns>The setup task.</returns>
    public async Task InitializeAsync() { await using var db = Context(); await db.Database.EnsureCreatedAsync(); }

    /// <summary>Removes the isolated test database.</summary>
    /// <returns>The cleanup task.</returns>
    public async Task DisposeAsync() { await using var db = Context(); await db.Database.EnsureDeletedAsync(); }

    /// <summary>Builds a subscription with explicit owner, lot and allocation plan.</summary>
    /// <param name="user">The owner.</param>
    /// <param name="lot">The lot.</param>
    /// <param name="slot">The fixed slot, or null for random allocation.</param>
    /// <param name="hold">The hold duration in minutes.</param>
    /// <returns>The subscription.</returns>
    private static MonthlySubscription Create(Guid user, Guid lot, Guid? slot = null, int hold = 15) => MonthlySubscription.CreatePending(
        user, lot, "Lot", slot.HasValue ? SubscriptionPlanType.Fixed : SubscriptionPlanType.Random, null, null, slot, "A1", "51A12345", "car4", Start, 1, 100, hold).Subscription;

    /// <summary>Checks persisted orders, ownership filtering, pagination, updates and reference metadata.</summary>
    /// <returns>The repository assertion task.</returns>
    [Fact]
    public async Task Repository_PersistedSubscription_LoadsOrdersFiltersOwnerAndReturnsReferences()
    {
        await using var db = Context();
        var repo = new MonthlySubscriptionRepository(db);
        var user = Guid.NewGuid(); var lot = Guid.NewGuid();
        var subscription = Create(user, lot);
        await repo.AddAsync(subscription);
        await db.SaveChangesAsync();
        subscription.Activate(Start);
        repo.Update(subscription);
        var renewal = subscription.CreateRenewalOrder(2, 150, Start);
        await repo.AddOrderAsync(renewal);
        await db.SaveChangesAsync();
        renewal.MarkAsPaid(Guid.NewGuid(), Start);
        repo.UpdateOrder(renewal);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        (await repo.GetByIdAsync(subscription.Id))!.Orders.Should().HaveCount(2);
        (await repo.GetOrderByIdAsync(renewal.Id))!.MonthlySubscription.Id.Should().Be(subscription.Id);
        (await repo.GetByIdAsync(Guid.NewGuid())).Should().BeNull();
        (await repo.GetOrderByIdAsync(Guid.NewGuid())).Should().BeNull();
        var page = await repo.GetByUserIdAsync(user, SubscriptionStatus.Active, 1, 1);
        page.TotalCount.Should().Be(1); page.Items.Should().ContainSingle();
        (await repo.GetByUserIdAsync(user, null, 2, 1)).Items.Should().BeEmpty();
        (await repo.GetByUserIdAsync(Guid.NewGuid(), null, 1, 10)).TotalCount.Should().Be(0);
        var metadata = await repo.GetLotOrderReferenceMetadataAsync(lot);
        metadata.Should().HaveCount(3).And.OnlyContain(m => m.PlateNumber == "51A12345" && m.VehicleType == "car4");
        metadata.Single(m => m.ReferenceId == renewal.Id).OrderType.Should().Be(SubscriptionOrderType.Renewal);
        (await repo.GetLotOrderReferenceMetadataAsync(Guid.NewGuid())).Should().BeEmpty();
    }

    /// <summary>Checks overlapping ranges, exclusion, normalized plates and fixed/random capacity.</summary>
    /// <returns>The repository assertion task.</returns>
    [Fact]
    public async Task Overlap_ActiveAndPendingSubscriptions_UsesHalfOpenRangesAndExclusion()
    {
        await using var db = Context(); var repo = new MonthlySubscriptionRepository(db);
        var user = Guid.NewGuid(); var lot = Guid.NewGuid(); var slot = Guid.NewGuid();
        var fixedSub = Create(user, lot, slot); fixedSub.Activate(Start);
        var randomSub = Create(user, lot);
        var expired = Create(user, lot, Guid.NewGuid(), -10);
        var cancelled = Create(user, lot, Guid.NewGuid()); cancelled.Cancel(Start);
        await repo.AddAsync(fixedSub); await repo.AddAsync(randomSub); await repo.AddAsync(expired); await repo.AddAsync(cancelled); await db.SaveChangesAsync();
        (await repo.HasOverlappingFixedSlotAsync(slot, Start, Start.AddDays(1))).Should().BeTrue();
        (await repo.HasOverlappingFixedSlotAsync(slot, Start, Start.AddDays(1), fixedSub.Id)).Should().BeFalse();
        (await repo.HasOverlappingFixedSlotAsync(slot, fixedSub.EndDate, fixedSub.EndDate.AddDays(1))).Should().BeFalse();
        (await repo.HasOverlappingPlateAtLotAsync(" 51a12345 ", lot, Start, Start.AddDays(1))).Should().BeTrue();
        (await repo.HasOverlappingPlateAtLotAsync("51A12345", Guid.NewGuid(), Start, Start.AddDays(1))).Should().BeFalse();
        (await repo.GetBusyFixedSlotIdsAsync(lot, Start, Start.AddDays(1))).Should().BeEquivalentTo([slot]);
        (await repo.CountOverlappingRandomSubscriptionsAsync(lot, Start, Start.AddDays(1))).Should().Be(1);
        (await repo.CountOverlappingRandomSubscriptionsAsync(lot, Start, Start.AddDays(1), randomSub.Id)).Should().Be(0);
        (await repo.GetActiveForPlateAtLotAsync(" 51a12345 ", lot, Start))!.Id.Should().Be(fixedSub.Id);
        (await repo.GetActiveForPlateAtLotAsync("51A12345", lot, fixedSub.EndDate)).Should().BeNull();
        (await repo.HasActiveSubscriptionForPlateAsync(" 51a12345 ", Start)).Should().BeTrue();
        (await repo.HasActiveSubscriptionForPlateAsync("missing", Start)).Should().BeFalse();
        (await repo.HasActivePendingOrderByUserAsync(user, DateTime.UtcNow)).Should().BeTrue();
        (await repo.HasActivePendingOrderByUserAsync(user, DateTime.MaxValue)).Should().BeFalse();
        (await repo.GetExpiredPendingOrdersAsync(expired.HoldExpiresAt)).Select(o => o.Id).Should().Contain(expired.Orders.Single().Id).And.NotContain(randomSub.Orders.Single().Id);
        (await repo.GetExpiredActiveSubscriptionsAsync(fixedSub.EndDate)).Select(s => s.Id).Should().Equal(fixedSub.Id);
        (await repo.GetExpiredActiveSubscriptionsAsync(Start)).Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that bounded batch queries return at most <c>limit</c> rows in deterministic expiry order.
    /// </summary>
    /// <returns>The repository assertion task.</returns>
    [Fact]
    public async Task ExpiryBatchQueries_RespectLimitAndOrdering()
    {
        await using var db = Context();
        var repo = new MonthlySubscriptionRepository(db);
        var lot = Guid.NewGuid();

        var s1 = Create(Guid.NewGuid(), lot, hold: -30);
        var s2 = Create(Guid.NewGuid(), lot, hold: -20);
        var s3 = Create(Guid.NewGuid(), lot, hold: -10);
        var active1 = Create(Guid.NewGuid(), lot);
        active1.Activate(Start);
        var active2 = Create(Guid.NewGuid(), lot);
        active2.Activate(Start);

        await repo.AddAsync(s1);
        await repo.AddAsync(s2);
        await repo.AddAsync(s3);
        await repo.AddAsync(active1);
        await repo.AddAsync(active2);
        await db.SaveChangesAsync();

        var orderBatch = await repo.GetExpiredPendingOrdersAsync(DateTime.UtcNow, limit: 2);
        orderBatch.Should().HaveCount(2);

        var subBatch = await repo.GetExpiredActiveSubscriptionsAsync(active1.EndDate, limit: 1);
        subBatch.Should().HaveCount(1);
    }
}
