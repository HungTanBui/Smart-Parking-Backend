using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Persistence.Context;
using SmartParking.Booking.Persistence.Repositories;

namespace SmartParking.Booking.Tests.Persistence;

/// <summary>
/// The settler's conditional updates must never overwrite a wallet confirmation that commits in between (review B1).
/// </summary>
public class ReservationExtensionAtomicUpdateTests : IAsyncLifetime
{
    private const string ConnectionString =
        @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Booking_ExtensionAtomicTests;Trusted_Connection=True;TrustServerCertificate=true;";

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

    private static async Task<ReservationExtension> SeedAwaitingAsync()
    {
        var start = DateTime.UtcNow.AddHours(1);
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            Guid.NewGuid(), "51F-12345", "Car4To7", start, start.AddHours(2),
            50000, 15, BookingType.Hourly, "Central Lot");
        var extension = ReservationExtension.Create(
            reservation.Id, reservation.UserId, start.AddHours(2), start.AddHours(3), 25_000, payNow: true, nowUtc: DateTime.UtcNow);

        await using var db = NewContext();
        db.Add(reservation);
        db.Add(extension);
        await db.SaveChangesAsync();
        return extension;
    }

    [Fact]
    public async Task SwitchToPayAtExit_AfterWalletConfirmCommitted_KeepsPaid()
    {
        var extension = await SeedAwaitingAsync();

        await using var settlerDb = NewContext();
        var settlerRepo = new ReservationExtensionRepository(settlerDb);
        var awaiting = await settlerRepo.GetAwaitingPaymentAsync(extension.ReservationId);
        awaiting.Should().ContainSingle();

        // Wallet confirmation commits between the settler's read and its write.
        var paymentId = Guid.NewGuid();
        await using (var confirmDb = NewContext())
        {
            var tracked = await confirmDb.Set<ReservationExtension>().SingleAsync(e => e.Id == extension.Id);
            tracked.MarkAsPaid(paymentId, DateTime.UtcNow);
            await confirmDb.SaveChangesAsync();
        }

        var switched = await settlerRepo.TrySwitchToPayAtExitAsync(extension.Id);

        switched.Should().BeFalse();
        await using var verifyDb = NewContext();
        var row = await verifyDb.Set<ReservationExtension>().AsNoTracking().SingleAsync(e => e.Id == extension.Id);
        row.Status.Should().Be(ReservationExtensionStatus.Paid);
        row.PaymentTransactionId.Should().Be(paymentId);
    }

    [Fact]
    public async Task SwitchToPayAtExit_WhileStillAwaiting_ChangesStatus()
    {
        var extension = await SeedAwaitingAsync();

        await using var db = NewContext();
        var switched = await new ReservationExtensionRepository(db).TrySwitchToPayAtExitAsync(extension.Id);

        switched.Should().BeTrue();
        var row = await db.Set<ReservationExtension>().AsNoTracking().SingleAsync(e => e.Id == extension.Id);
        row.Status.Should().Be(ReservationExtensionStatus.PayAtExit);
    }
}
