// Bug: B-02
// Expected: "one Pending reservation per user" is enforced by the database, not only by a check-then-insert in the handler,
//          so two concurrent create requests cannot both succeed.
// Fix at:  src/Services/Booking/SmartParking.Booking.Persistence/Configurations/ReservationConfiguration.cs (~line 80-95: only
//          non-unique IX_Reservations_UserId_Status exists) and CreatePendingReservationCommandHandler.cs:57-61 (HasActivePending
//          check then insert) must translate the unique violation into ACTIVE_RESERVATION_EXISTS.
// Owner:   Trần Đình Quốc Hưng
// Assumption: the guard is a unique filtered index on UserId where Status = Pending (a SQL Server filter text that mentions Status).
//          A pure in-process lock would not satisfy this test, on purpose: it does not protect multiple Booking instances.
// The handler-level race cannot be shown with mocks without simulating the very index the fix adds; the E2E script covers it.
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Persistence.Context;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "B-02")]
public class B02_OnePendingPerUserTests
{
    [Fact]
    public void Model_WhenUserCreatesPendingReservations_ShouldHaveUniqueFilteredIndexOnUserForPending()
    {
        // Arrange: building the model needs no live connection
        var options = new DbContextOptionsBuilder<BookingDbContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=SmartParking_Booking_ModelOnly;Trusted_Connection=True;TrustServerCertificate=true;")
            .Options;
        using var db = new BookingDbContext(options);

        // Act
        var entity = db.Model.FindEntityType(typeof(Reservation))!;
        var guard = entity.GetIndexes().FirstOrDefault(i =>
            i.IsUnique &&
            i.Properties.Any(p => p.Name == nameof(Reservation.UserId)) &&
            (i.GetFilter() ?? string.Empty).Contains("Status", StringComparison.OrdinalIgnoreCase));

        // Assert
        guard.Should().NotBeNull(
            "B-02: Reservations has no unique filtered index on (UserId) WHERE Status = Pending; the handler's check-then-insert " +
            "lets two concurrent requests both create a Pending reservation");
    }
}
