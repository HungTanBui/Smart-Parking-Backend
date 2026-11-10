using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Repositories;
using SmartParking.Shared.Contracts.Events.Booking;
using Xunit;

namespace SmartParking.Parking.Tests.Infrastructure;

public class ReservationEventsTests
{
    private static Reservation Pending() => Reservation.CreatePending(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B-05",
        Guid.NewGuid(), "51A-99999", "car4",
        DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);

    [Fact]
    public void New_reservation_publishes_created_with_hold()
    {
        var r = Pending();

        var evt = ReservationEvents.TryCreate(r, EntityState.Added, null);

        evt.Should().BeEquivalentTo(new ReservationCreatedEvent(r.Id, r.UserId, 30_000, r.HoldExpiresAt));
    }

    [Fact]
    public void Status_changes_publish_matching_event()
    {
        var confirmed = Pending();
        confirmed.MarkAsConfirmed();
        var cancelled = Pending();
        cancelled.MarkAsCancelled();
        var expired = Pending();
        expired.MarkAsExpired();

        ReservationEvents.TryCreate(confirmed, EntityState.Modified, ReservationStatus.Pending).Should().BeOfType<ReservationConfirmedEvent>();
        ReservationEvents.TryCreate(cancelled, EntityState.Modified, ReservationStatus.Pending).Should().BeOfType<ReservationCancelledEvent>();
        ReservationEvents.TryCreate(expired, EntityState.Modified, ReservationStatus.Pending).Should().BeOfType<ReservationExpiredEvent>();
    }

    [Fact]
    public void Late_payment_confirmation_publishes_confirmed()
    {
        var r = Pending();
        r.MarkAsExpired();
        r.MarkAsConfirmedAfterLatePayment();

        ReservationEvents.TryCreate(r, EntityState.Modified, ReservationStatus.Expired)
            .Should().BeEquivalentTo(new ReservationConfirmedEvent(r.Id, r.UserId));
    }

    [Fact]
    public void Unchanged_status_publishes_nothing()
    {
        var r = Pending();
        r.MarkAsConfirmed();

        ReservationEvents.TryCreate(r, EntityState.Modified, ReservationStatus.Confirmed).Should().BeNull();
        ReservationEvents.TryCreate(Pending(), EntityState.Unchanged, ReservationStatus.Pending).Should().BeNull();
    }
}
