namespace SmartParking.Parking.Domain.Entities;

public class AttendancePeriodLock
{
    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public DateOnly FromDate { get; private set; }
    public DateOnly ToDate { get; private set; }
    public Guid LockedBy { get; private set; }
    public DateTimeOffset LockedAt { get; private set; }

    public ParkingLot ParkingLot { get; private set; } = null!;

    private AttendancePeriodLock()
    {
    }

    /// <summary>
    /// Creates an inclusive attendance period lock of at most 62 days.
    /// </summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="fromDate">The first locked work date.</param>
    /// <param name="toDate">The last locked work date.</param>
    /// <param name="lockedBy">The manager creating the lock.</param>
    /// <param name="lockedAt">The UTC creation timestamp.</param>
    /// <returns>A validated attendance period lock.</returns>
    public static AttendancePeriodLock Create(
        Guid parkingLotId,
        DateOnly fromDate,
        DateOnly toDate,
        Guid lockedBy,
        DateTimeOffset lockedAt)
    {
        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Parking lot ID is required.", nameof(parkingLotId));
        }

        if (lockedBy == Guid.Empty)
        {
            throw new ArgumentException("Locking user ID is required.", nameof(lockedBy));
        }

        var days = toDate.DayNumber - fromDate.DayNumber + 1;
        if (days is < 1 or > 62)
        {
            throw new ArgumentException("Attendance lock period must contain between 1 and 62 days.", nameof(toDate));
        }

        return new AttendancePeriodLock
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            FromDate = fromDate,
            ToDate = toDate,
            LockedBy = lockedBy,
            LockedAt = lockedAt.ToUniversalTime()
        };
    }
}
