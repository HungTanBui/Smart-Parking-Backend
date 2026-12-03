namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>Number of slots of a lot in each status (SRS 3.2.1: availability is computed from the slots).</summary>
/// <param name="Total">Total active non-penalty slots available for driver parking.</param>
/// <param name="Available">Effective available non-penalty slots.</param>
/// <param name="Reserved">Effective reserved non-penalty slots.</param>
/// <param name="Occupied">Effective occupied non-penalty slots.</param>
/// <param name="Maintenance">Effective maintenance non-penalty slots.</param>
/// <param name="Unavailable">Effective unavailable non-penalty slots.</param>
/// <param name="PenaltySlotCount">Total active effective penalty slots.</param>
/// <param name="AvailablePenaltySlotCount">Effective available penalty slots.</param>
public sealed record LotSlotCounts(
    int Total,
    int Available,
    int Reserved,
    int Occupied,
    int Maintenance,
    int Unavailable = 0,
    int PenaltySlotCount = 0,
    int AvailablePenaltySlotCount = 0)
{
    public static readonly LotSlotCounts Empty = new(0, 0, 0, 0, 0, 0, 0, 0);
}

/// <summary>
/// Aggregated slot counts per status for a single floor belonging to a parking lot.
/// </summary>
/// <param name="ParkingLotId">Owning parking lot identifier.</param>
/// <param name="FloorId">Floor identifier.</param>
/// <param name="Total">Total active non-penalty slots on the floor.</param>
/// <param name="Available">Effective available non-penalty slots on the floor.</param>
/// <param name="Reserved">Effective reserved non-penalty slots on the floor.</param>
/// <param name="Occupied">Effective occupied non-penalty slots on the floor.</param>
/// <param name="Maintenance">Effective maintenance non-penalty slots on the floor.</param>
/// <param name="Unavailable">Effective unavailable non-penalty slots on the floor.</param>
/// <param name="PenaltySlotCount">Total active effective penalty slots on the floor.</param>
/// <param name="AvailablePenaltySlotCount">Effective available penalty slots on the floor.</param>
public sealed record FloorSlotCounts(
    Guid ParkingLotId,
    Guid FloorId,
    int Total,
    int Available,
    int Reserved,
    int Occupied,
    int Maintenance,
    int Unavailable = 0,
    int PenaltySlotCount = 0,
    int AvailablePenaltySlotCount = 0);
