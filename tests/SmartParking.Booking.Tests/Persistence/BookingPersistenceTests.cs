using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Persistence.Context;
using SmartParking.Booking.Persistence.Repositories;

namespace SmartParking.Booking.Tests.Persistence;

public class BookingPersistenceTests : IAsyncLifetime
{
    private const string ConnectionString =
        @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Booking_RepositoryTests;Trusted_Connection=True;TrustServerCertificate=true;";

    private static BookingDbContext NewContext() =>
        new(new DbContextOptionsBuilder<BookingDbContext>().UseSqlServer(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task ReservationRepository_And_UnitOfWork_ShouldExecuteCrudAndQueries()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(1);
        var end = DateTime.UtcNow.AddHours(3);

        var r = Reservation.CreatePending(
            lotId, floorId, zoneId, slotId, "A-01",
            userId, "51F-12345", "Car4To7", start, end,
            50000, 15, BookingType.Hourly, "Central Lot");

        // 1. AddAsync and SaveChangesAsync via UnitOfWork
        await using (var db = NewContext())
        {
            var repo = new ReservationRepository(db);
            var uow = new UnitOfWork(db);

            await repo.AddAsync(r);
            await uow.SaveChangesAsync();
        }

        // 2. GetByIdAsync & GetByCodeAsync
        await using (var db = NewContext())
        {
            var repo = new ReservationRepository(db);

            var byId = await repo.GetByIdAsync(r.Id);
            byId.Should().NotBeNull();
            byId!.SlotCode.Should().Be("A-01");

            var byCode = await repo.GetByCodeAsync(r.ReservationCode);
            byCode.Should().NotBeNull();
            byCode!.Id.Should().Be(r.Id);

            (await repo.GetByCodeAsync("")).Should().BeNull();
            (await repo.GetByCodeAsync("NON-EXISTENT")).Should().BeNull();

            // 3. GetActiveByUserIdAsync
            var activeUserRes = await repo.GetActiveByUserIdAsync(userId);
            activeUserRes.Should().NotBeNull();
            activeUserRes!.Id.Should().Be(r.Id);

            // 4. HasActivePendingReservationAsync
            (await repo.HasActivePendingReservationAsync(userId)).Should().BeTrue();
            (await repo.HasActivePendingReservationAsync(Guid.NewGuid())).Should().BeFalse();

            // 5. HasOverlappingReservationAsync
            (await repo.HasOverlappingReservationAsync(slotId, start.AddMinutes(10), end.AddMinutes(-10))).Should().BeTrue();
            (await repo.HasOverlappingReservationAsync(slotId, end.AddHours(1), end.AddHours(2))).Should().BeFalse();

            // 6. GetBusySlotIdsAsync
            var busySlots = await repo.GetBusySlotIdsAsync(lotId, start.AddMinutes(10), end.AddMinutes(-10));
            busySlots.Should().Contain(slotId);

            // 6b. GetActiveIntervalsByLotAsync
            var intervals = await repo.GetActiveIntervalsByLotAsync(lotId, start.AddHours(-1), end.AddHours(1));
            intervals.Should().ContainSingle(i => i.SlotCode == "A-01" && i.StartTime == start && i.EndTime == end);

            var filteredSlotIntervals = await repo.GetActiveIntervalsByLotAsync(lotId, start.AddHours(-1), end.AddHours(1), "a-01");
            filteredSlotIntervals.Should().HaveCount(1);

            var nonMatchingSlotIntervals = await repo.GetActiveIntervalsByLotAsync(lotId, start.AddHours(-1), end.AddHours(1), "Z-99");
            nonMatchingSlotIntervals.Should().BeEmpty();

            var nonOverlappingWindow = await repo.GetActiveIntervalsByLotAsync(lotId, end.AddHours(1), end.AddHours(2));
            nonOverlappingWindow.Should().BeEmpty();

            // 7. HasActiveReservationForPlateAsync
            (await repo.HasActiveReservationForPlateAsync("51F-12345", DateTime.UtcNow)).Should().BeTrue();
            (await repo.HasActiveReservationForPlateAsync("51F12345", DateTime.UtcNow)).Should().BeTrue();
            (await repo.HasActiveReservationForPlateAsync("", DateTime.UtcNow)).Should().BeFalse();
            (await repo.HasActiveReservationForPlateAsync("99A-99999", DateTime.UtcNow)).Should().BeFalse();

            // 8. GetPagedByUserAsync
            var (items, total) = await repo.GetPagedByUserAsync(userId, ReservationStatus.Pending, "51F", 1, 10);
            total.Should().Be(1);
            items.Should().HaveCount(1);

            // 9. GetExpiredPendingReservationsAsync (none yet as hold is in future)
            var expired = await repo.GetExpiredPendingReservationsAsync(DateTime.UtcNow);
            expired.Should().BeEmpty();

            // 10. Update & MarkAsConfirmed
            byId!.MarkAsConfirmed();
            repo.Update(byId);
            await db.SaveChangesAsync();
        }

        // 11. GetActiveConfirmedForPlateAsync (including punctuation variations from camera OCR)
        await using (var db = NewContext())
        {
            var repo = new ReservationRepository(db);
            var confirmed = await repo.GetActiveConfirmedForPlateAsync("51F-123.45", lotId, start.AddMinutes(10));
            confirmed.Should().NotBeNull();
            confirmed!.Id.Should().Be(r.Id);

            // The exit camera formats plates differently from what the customer typed when booking.
            (await repo.GetActiveConfirmedForPlateAsync("51F12345", lotId, start.AddMinutes(10)))?.Id.Should().Be(r.Id);
            (await repo.GetActiveConfirmedForPlateAsync("51f-123.45", lotId, start.AddMinutes(10)))?.Id.Should().Be(r.Id);
            (await repo.GetActiveConfirmedForPlateAsync("51F12346", lotId, start.AddMinutes(10))).Should().BeNull();
        }

        // 12. UnitOfWork SaveChangesAsync with new entity
        await using (var db = NewContext())
        {
            var repo = new ReservationRepository(db);
            var uow = new UnitOfWork(db);

            var rNew = Reservation.CreatePending(
                lotId, floorId, zoneId, Guid.NewGuid(), "B-02",
                userId, "51F-99999", "Car4To7", start, end,
                50000, 15);
            await repo.AddAsync(rNew);
            var affected = await uow.SaveChangesAsync();
            affected.Should().BeGreaterThan(0);

            var check = await repo.GetByIdAsync(rNew.Id);
            check.Should().NotBeNull();
        }
    }

    [Fact]
    public void UtcDateTimeConverter_ShouldConvertCorrectly()
    {
        var converter = new UtcDateTimeConverter();
        var dt = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Unspecified);

        var toDb = converter.ConvertToProvider(dt);
        var fromDb = converter.ConvertFromProvider(toDb);

        fromDb.Should().NotBeNull();
        ((DateTime)fromDb!).Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public async Task HistoryQueries_ShouldFilterAllFiveLifecycleStatesSearchAndSummarize()
    {
        var userId = Guid.NewGuid();
        var lapsedUserId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var livePending = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            userId, "51H-111.11", "car4", now.AddHours(2), now.AddHours(4),
            50_000, holdDurationMinutes: 15, parkingLotName: "Bãi xe nhiều tầng A");

        var lapsedPending = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-02",
            lapsedUserId, "51H-222.22", "car4", now.AddHours(2), now.AddHours(4),
            50_000, holdDurationMinutes: -5, parkingLotName: "Bãi xe ngoài trời B");

        var confirmedFuture = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B-01",
            userId, "51F-123.45", "ev", now.AddHours(3), now.AddHours(5),
            60_000, holdDurationMinutes: 15, parkingLotName: "Bãi xe ngoài trời B");
        confirmedFuture.MarkAsConfirmed();

        var activeNow = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "EV-01",
            userId, "51K-999.99", "ev", now.AddHours(-1), now.AddHours(1),
            60_000, holdDurationMinutes: 15, parkingLotName: "Bãi xe ngầm C");
        activeNow.MarkAsConfirmed();

        var pastPaidExpired = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C-01",
            userId, "51A-333.33", "car4", now.AddHours(-5), now.AddHours(-2),
            40_000, holdDurationMinutes: 15, parkingLotName: "Bãi xe nhiều tầng A");
        pastPaidExpired.MarkAsConfirmed();

        var completedStay = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C-02",
            userId, "51A-444.44", "car4", now.AddHours(-6), now.AddHours(-4),
            40_000, holdDurationMinutes: 15, parkingLotName: "Bãi xe nhiều tầng A");
        completedStay.MarkAsConfirmed();
        completedStay.MarkAsCompleted();

        var cancelled = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "D-01",
            userId, "51A-555.55", "car4", now.AddHours(4), now.AddHours(6),
            40_000, holdDurationMinutes: 15, parkingLotName: "Bãi xe ngầm C");
        cancelled.MarkAsCancelled(100);

        var unpaidExpired = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "D-02",
            userId, "51A-666.66", "car4", now.AddHours(4), now.AddHours(6),
            40_000, holdDurationMinutes: 15, parkingLotName: "Bãi xe ngầm C");
        unpaidExpired.MarkAsExpired();

        var failed = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "F-01",
            userId, "51A-777.77", "car4", now.AddHours(4), now.AddHours(6),
            40_000, holdDurationMinutes: 15, parkingLotName: "Bãi xe ngầm C");
        failed.MarkAsFailed("concurrent");

        var otherUserReservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Z-99",
            otherUserId, "99Z-999.99", "car4", now.AddHours(2), now.AddHours(3),
            30_000, holdDurationMinutes: 15, parkingLotName: "Bãi xe ngầm C");

        await using (var db = NewContext())
        {
            var repo = new ReservationRepository(db);
            var uow = new UnitOfWork(db);
            foreach (var item in new[]
            {
                livePending, lapsedPending, confirmedFuture, activeNow,
                pastPaidExpired, completedStay, cancelled, unpaidExpired, failed, otherUserReservation
            })
            {
                await repo.AddAsync(item);
            }
            await uow.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new ReservationRepository(db);

            var summary = await repo.GetHistorySummaryByUserAsync(userId, null, now);
            summary.Total.Should().Be(7);
            summary.PendingPayment.Should().Be(1);
            summary.Confirmed.Should().Be(2);
            summary.Active.Should().Be(0);
            summary.Expired.Should().Be(2);
            summary.Cancelled.Should().Be(2);

            (await repo.GetHistoryPagedByUserAsync(userId, "pending_payment", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { livePending.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "payment_pending", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { livePending.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "confirmed", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { confirmedFuture.Id, activeNow.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "parking_pending", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { confirmedFuture.Id, activeNow.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "active", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { confirmedFuture.Id, activeNow.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "expired", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { pastPaidExpired.Id, completedStay.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "cancelled", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { cancelled.Id, unpaidExpired.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "pending", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { livePending.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "canceled", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { cancelled.Id, unpaidExpired.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "completed", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { completedStay.Id });

            (await repo.GetHistoryPagedByUserAsync(userId, "unknown_status", null, 1, 10, now)).TotalCount.Should().Be(7);

            // Lapsed unpaid Pending hold behaves identically to Cancelled in history & summary
            var lapsedSummary = await repo.GetHistorySummaryByUserAsync(lapsedUserId, null, now);
            lapsedSummary.Total.Should().Be(1);
            lapsedSummary.PendingPayment.Should().Be(0);
            lapsedSummary.Cancelled.Should().Be(1);
            (await repo.GetHistoryPagedByUserAsync(lapsedUserId, "cancelled", null, 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { lapsedPending.Id });

            // Search by lot name and separator-stripped license plate
            (await repo.GetHistoryPagedByUserAsync(userId, null, "ngoài trời B", 1, 10, now)).TotalCount.Should().Be(1);
            (await repo.GetHistoryPagedByUserAsync(userId, null, "51F12345", 1, 10, now)).Items
                .Select(x => x.Id).Should().BeEquivalentTo(new[] { confirmedFuture.Id });

            var emptySummary = await repo.GetHistorySummaryByUserAsync(Guid.NewGuid(), null, now);
            emptySummary.Total.Should().Be(0);
        }
    }

    /// <summary>
    /// Verifies that <see cref="UnitOfWork.SaveChangesAsync"/> translates SQL Server unique index violations
    /// into <see cref="SmartParking.Booking.Application.Common.Exceptions.UniqueConstraintViolationException"/>.
    /// </summary>
    [Fact]
    public async Task UnitOfWork_SaveChangesAsync_OnDuplicatePendingUser_ThrowsUniqueConstraintViolationException()
    {
        var userId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(1);
        var first = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "U-01",
            userId, "51A-11111", "car4", start, start.AddHours(1), 20_000, 15);
        var second = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "U-02",
            userId, "51A-22222", "car4", start.AddHours(2), start.AddHours(3), 20_000, 15);

        await using (var db = NewContext())
        {
            var repo = new ReservationRepository(db);
            var uow = new UnitOfWork(db);
            await repo.AddAsync(first);
            await uow.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var repo = new ReservationRepository(db);
            var uow = new UnitOfWork(db);
            await repo.AddAsync(second);
            Func<Task> act = () => uow.SaveChangesAsync();
            await act.Should().ThrowAsync<SmartParking.Booking.Application.Common.Exceptions.UniqueConstraintViolationException>();
        }
    }
}
