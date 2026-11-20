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
}
