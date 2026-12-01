namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>Number of slots of a lot in each status (SRS 3.2.1: availability is computed from the slots).</summary>
public sealed record LotSlotCounts(int Total, int Available, int Reserved, int Occupied, int Maintenance, int Unavailable = 0)
{
    public static readonly LotSlotCounts Empty = new(0, 0, 0, 0, 0, 0);
}

/// <summary>
/// Aggregated slot counts per status for a single floor belonging to a parking lot.
/// </summary>
/// <param name="ParkingLotId">Owning parking lot identifier.</param>
/// <param name="FloorId">Floor identifier.</param>
/// <param name="Total">Total active slots on the floor.</param>
/// <param name="Available">Effective available slots on the floor.</param>
/// <param name="Reserved">Effective reserved slots on the floor.</param>
/// <param name="Occupied">Effective occupied slots on the floor.</param>
/// <param name="Maintenance">Effective maintenance slots on the floor.</param>
/// <param name="Unavailable">Effective unavailable slots on the floor.</param>
public sealed record FloorSlotCounts(
    Guid ParkingLotId,
    Guid FloorId,
    int Total,
    int Available,
    int Reserved,
    int Occupied,
    int Maintenance,
    int Unavailable = 0);
