using IPublishEndpoint = MassTransit.IPublishEndpoint;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Shared.Contracts.Events.Booking;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

/// <summary>
/// Implements the Unit of Work pattern using EF Core's ParkingDbContext, handling unique constraint and optimistic concurrency conflicts.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    // SQL Server: duplicate key in a unique index (2601) or unique constraint (2627)
    private static readonly int[] UniqueViolationErrors = [2601, 2627];

    private readonly ParkingDbContext _context;
    private readonly IPublishEndpoint _publishEndpoint;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitOfWork"/> class.
    /// </summary>
    /// <param name="context">Parking database context.</param>
    /// <param name="publishEndpoint">Scoped publisher; with the bus outbox its messages are saved in the same transaction.</param>
    public UnitOfWork(ParkingDbContext context, IPublishEndpoint publishEndpoint)
    {
        _context = context;
        _publishEndpoint = publishEndpoint;
    }

    /// <summary>
    /// Persists all tracked changes to the database within a transactional boundary.
    /// Translates SQL unique index violations and optimistic concurrency conflicts into typed application exceptions.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of state entries written to the database.</returns>
    /// <exception cref="UniqueConstraintViolationException">Thrown when a database unique constraint or unique index is violated.</exception>
    /// <exception cref="ConcurrencyException">Thrown when an optimistic concurrency token mismatch occurs.</exception>
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Every reservation change (API, gRPC, worker, saga consumer) goes through here, so each lifecycle step is published once.
        var events = _context.ChangeTracker.Entries<Reservation>()
            .Select(e => ReservationEvents.TryCreate(
                e.Entity,
                e.State,
                e.State == EntityState.Added ? null : e.Property(r => r.Status).OriginalValue))
            .OfType<object>()
            .ToList();

        foreach (var evt in events)
        {
            await _publishEndpoint.Publish(evt, evt.GetType(), cancellationToken);
        }

        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyException("Ô đỗ vừa được cập nhật bởi thao tác khác. Vui lòng thử lại.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && UniqueViolationErrors.Contains(sql.Number))
        {
            throw new UniqueConstraintViolationException(ex);
        }
    }
}

/// <summary>
/// Maps reservation lifecycle changes to integration events for the booking saga.
/// </summary>
public static class ReservationEvents
{
    /// <summary>
    /// Builds the event for a reservation created or moved to Confirmed/Cancelled/Expired in this save.
    /// </summary>
    /// <param name="r">The tracked reservation.</param>
    /// <param name="state">Its change-tracker state.</param>
    /// <param name="originalStatus">Status loaded from the database; null for a new row.</param>
    /// <returns>The event, or null when the lifecycle did not move.</returns>
    public static object? TryCreate(Reservation r, EntityState state, ReservationStatus? originalStatus)
    {
        if (state == EntityState.Added)
        {
            return new ReservationCreatedEvent(r.Id, r.UserId, r.TotalAmount, r.HoldExpiresAt);
        }

        if (state != EntityState.Modified || originalStatus == r.Status)
        {
            return null;
        }

        return r.Status switch
        {
            ReservationStatus.Confirmed => new ReservationConfirmedEvent(r.Id, r.UserId),
            ReservationStatus.Cancelled => new ReservationCancelledEvent(r.Id, r.UserId),
            ReservationStatus.Expired => new ReservationExpiredEvent(r.Id, r.UserId),
            _ => null
        };
    }
}
