namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>Number of slots of a lot in each status (SRS 3.2.1: availability is computed from the slots).</summary>
public sealed record LotSlotCounts(int Total, int Available, int Reserved, int Occupied, int Maintenance, int Unavailable = 0)
{
    public static readonly LotSlotCounts Empty = new(0, 0, 0, 0, 0, 0);
}
