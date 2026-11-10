using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Persistence.Context;
using SmartParking.Shared.Contracts.Events.Booking;

namespace SmartParking.Payment.Persistence.Repositories;

/// <summary>
/// Unit of work implementation coordinating database state persistence.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    private readonly PaymentDbContext _context;
    private readonly IPublishEndpoint _publishEndpoint;
    private readonly ILogger<UnitOfWork>? _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitOfWork"/> class.
    /// </summary>
    /// <param name="context">Payment database context.</param>
    /// <param name="publishEndpoint">Scoped publisher; with the bus outbox its messages are saved in the same transaction.</param>
    /// <param name="logger">Optional logger for booking payments that cannot be reported to the saga.</param>
    public UnitOfWork(PaymentDbContext context, IPublishEndpoint publishEndpoint, ILogger<UnitOfWork>? logger = null)
    {
        _context = context;
        _publishEndpoint = publishEndpoint;
        _logger = logger;
    }

    /// <summary>
    /// Publishes a <see cref="BookingPaymentSucceededEvent"/> for every booking payment completed in this unit of work,
    /// then saves all changes (the outbox rows are written in the same transaction).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of state entries written to the database.</returns>
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Every success path (IPN, webhook, return URL, PayOS query, wallet) goes through here, so none can forget the event.
        var events = _context.ChangeTracker.Entries<PaymentTransaction>()
            .Select(e => BookingPaymentEvents.TryCreate(
                e.Entity,
                e.State,
                e.State == EntityState.Added ? null : e.Property(p => p.Status).OriginalValue,
                _logger))
            .OfType<BookingPaymentSucceededEvent>()
            .ToList();

        foreach (var evt in events)
        {
            await _publishEndpoint.Publish(evt, cancellationToken);
        }

        return await _context.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// Decides which payment changes are booking payments that just completed.
/// </summary>
public static class BookingPaymentEvents
{
    /// <summary>
    /// Builds the event when a booking deposit becomes successful in this save (newly added as success, or moved to success).
    /// </summary>
    /// <param name="tx">The tracked payment transaction.</param>
    /// <param name="state">Its change-tracker state.</param>
    /// <param name="originalStatus">Status loaded from the database; null for a new row.</param>
    /// <param name="logger">Optional logger; warns when a completed booking payment has no payer.</param>
    /// <returns>The event, or null when nothing completed.</returns>
    public static BookingPaymentSucceededEvent? TryCreate(
        PaymentTransaction tx, EntityState state, PaymentStatus? originalStatus, ILogger? logger = null)
    {
        var justCompleted = tx.Status == PaymentStatus.Success
            && (state == EntityState.Added || (state == EntityState.Modified && originalStatus != PaymentStatus.Success));

        if (!justCompleted
            || tx.PaymentType != PaymentType.BookingDeposit
            || !Guid.TryParse(tx.OrderReferenceId, out var reservationId))
        {
            return null;
        }

        if (tx.UserId is not { } userId)
        {
            // Without a payer the saga can neither confirm nor refund this money, so it must be visible to support.
            logger?.LogWarning(
                "Booking payment {PaymentId} for reservation {ReservationId} completed without a user id; no saga event was published",
                tx.Id, reservationId);
            return null;
        }

        return new BookingPaymentSucceededEvent(
            reservationId, tx.Id, userId, tx.Amount, tx.PaymentMethod.ToString(), tx.PayDate ?? DateTime.UtcNow);
    }
}
