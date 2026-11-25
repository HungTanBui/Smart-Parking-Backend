using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// Slot information returned from the Parking service.
/// </summary>
/// <param name="SlotId">Slot identifier.</param>
/// <param name="SlotCode">Slot code (e.g., A01).</param>
/// <param name="FloorId">Floor identifier.</param>
/// <param name="FloorNumber">Floor number.</param>
/// <param name="ZoneId">Zone identifier.</param>
/// <param name="ZoneName">Zone name.</param>
/// <param name="VehicleType">Compatible vehicle type.</param>
/// <param name="CurrentStatus">Current status string (Available, Reserved, Occupied, Maintenance).</param>
/// <param name="ParkingLotId">Parent parking lot identifier.</param>
/// <param name="ParkingLotName">Parking lot name.</param>
/// <param name="IsActive">Whether the slot is active.</param>
/// <param name="IsBookable">Whether the slot is currently bookable.</param>
/// <param name="Reason">Reason if not bookable.</param>
public sealed record BookableSlotInfo(
    Guid SlotId,
    string SlotCode,
    Guid FloorId,
    int FloorNumber,
    Guid ZoneId,
    string ZoneName,
    string VehicleType,
    string CurrentStatus,
    Guid ParkingLotId,
    string ParkingLotName,
    bool IsActive,
    bool IsBookable,
    string Reason);

/// <summary>
/// Result of attempting to hold a slot in the Parking service.
/// </summary>
/// <param name="Success">Whether the hold succeeded or was already held.</param>
/// <param name="Message">Outcome message or reason for failure.</param>
/// <param name="SlotCode">Slot code.</param>
/// <param name="FloorId">Floor identifier.</param>
/// <param name="ZoneId">Zone identifier.</param>
public sealed record SlotHoldResult(
    bool Success,
    string Message,
    string SlotCode,
    Guid FloorId,
    Guid ZoneId);

/// <summary>
/// Gateway contract for calling the Parking service via internal gRPC.
/// </summary>
public interface IParkingSlotGateway
{
    /// <summary>
    /// Gets bookability status and metadata for a specific slot.
    /// </summary>
    /// <param name="slotId">Slot identifier.</param>
    /// <param name="parkingLotId">Optional parking lot identifier for validation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Slot info or null if not found.</returns>
    Task<BookableSlotInfo?> GetBookableSlotAsync(Guid slotId, Guid? parkingLotId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets all active slots of a parking lot (optionally filtered by floor number).
    /// </summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="floorNumber">Optional floor number filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of slots.</returns>
    Task<IReadOnlyList<BookableSlotInfo>> GetSlotsOfLotAsync(Guid parkingLotId, int? floorNumber = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Temporarily marks a slot as Reserved in the Parking service.
    /// </summary>
    /// <param name="slotId">Slot identifier.</param>
    /// <param name="reservationId">Reservation identifier for idempotency.</param>
    /// <param name="reservedUntilUtc">Hold expiration timestamp (UTC).</param>
    /// <param name="userId">User identifier.</param>
    /// <param name="plateNumber">Plate number.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Hold result.</returns>
    Task<SlotHoldResult> HoldSlotAsync(Guid slotId, Guid reservationId, DateTime reservedUntilUtc, Guid userId, string plateNumber, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases a slot hold back to Available in the Parking service.
    /// </summary>
    /// <param name="slotId">Slot identifier.</param>
    /// <param name="reservationId">Reservation identifier for idempotency.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if release was successful or already released.</returns>
    Task<bool> ReleaseSlotHoldAsync(Guid slotId, Guid reservationId, CancellationToken cancellationToken = default);

    /// <summary>Releases the hold only if it is still held for <paramref name="plateNumber"/> (never another booking's hold).</summary>
    Task<bool> ReleaseSlotHoldForPlateAsync(Guid slotId, Guid reservationId, string plateNumber, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the effective pricing policy terms for a parking lot: tariff + weekly peak schedule.
    /// </summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Pricing terms; the default tariff without peak windows when Parking cannot be reached.</returns>
    Task<PricingTerms> GetLotPricingAsync(Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the manager assigned to a parking lot.
    /// </summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The manager user id, or null when the lot has no manager, is unknown or Parking cannot be reached.</returns>
    Task<Guid?> GetLotManagerIdAsync(Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a staff member has an active assignment at a parking lot.
    /// </summary>
    /// <param name="staffUserId">Staff user identifier.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when on duty there; false otherwise, including when Parking cannot be reached.</returns>
    Task<bool> IsStaffOnDutyAsync(Guid staffUserId, Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a customer accepted the parking policy in force at a lot.
    /// </summary>
    /// <param name="userId">Customer identifier.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True or false; null when Parking does not know the lot.</returns>
    /// <exception cref="Common.Exceptions.ServiceUnavailableException">Parking cannot be reached.</exception>
    Task<bool?> HasAcceptedLotPolicyAsync(Guid userId, Guid parkingLotId, CancellationToken cancellationToken = default);
}
