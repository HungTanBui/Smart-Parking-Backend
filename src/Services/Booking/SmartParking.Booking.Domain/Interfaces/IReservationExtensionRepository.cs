using SmartParking.Booking.Domain.Entities;

namespace SmartParking.Booking.Domain.Interfaces;

/// <summary>
/// Repository contract for managing <see cref="ReservationExtension"/> records.
/// </summary>
public interface IReservationExtensionRepository
{
    /// <summary>
    /// Retrieves a reservation extension by its identifier (tracked for updates).
    /// </summary>
    /// <param name="id">Extension identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The extension entity, or <c>null</c> if not found.</returns>
    Task<ReservationExtension?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a reservation extension along with its parent <see cref="Reservation"/> (read-only).
    /// </summary>
    /// <param name="id">Extension identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The extension with parent reservation, or <c>null</c> if not found.</returns>
    Task<ReservationExtension?> GetByIdWithReservationAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the reservation already has an extension awaiting payment.
    /// </summary>
    /// <param name="reservationId">Parent reservation identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if an AwaitingPayment extension exists; otherwise <c>false</c>.</returns>
    Task<bool> HasAwaitingPaymentAsync(Guid reservationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sums the VND amount of all paid extensions for a reservation.
    /// </summary>
    /// <param name="reservationId">Parent reservation identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Total paid extension amount in VND.</returns>
    Task<long> GetPaidAmountSumAsync(Guid reservationId, CancellationToken cancellationToken = default);

    /// <summary>Returns where the earliest not-yet-paid extension starts (its old end time), or null when every extension is paid.</summary>
    /// <param name="reservationId">Parent reservation identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>End of the paid window, or null.</returns>
    Task<DateTime?> GetPaidWindowEndAsync(Guid reservationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new reservation extension record.
    /// </summary>
    /// <param name="extension">Extension entity to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddAsync(ReservationExtension extension, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a reservation extension entity as modified.
    /// </summary>
    /// <param name="extension">Extension entity to update.</param>
    void Update(ReservationExtension extension);
}
