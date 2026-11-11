namespace SmartParking.Parking.Domain.Entities;

public class Shift
{
    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }
    public int BreakMinutes { get; private set; }

    /// <summary>Local Vietnam time the fixed break starts; null when the shift has no break.</summary>
    public TimeOnly? BreakStartTime { get; private set; }

    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public ParkingLot ParkingLot { get; private set; } = null!;

    public bool IsOvernight => EndTime <= StartTime;
    public int DurationMinutes => CalculateDurationMinutes(StartTime, EndTime);
    public int PaidMinutes => DurationMinutes - BreakMinutes;

    /// <summary>Minutes from the shift start to the break start; null when there is no break.</summary>
    public int? BreakOffsetMinutes => BreakStartTime is { } breakStart
        ? (int)CalculateOffset(StartTime, breakStart).TotalMinutes
        : null;

    private Shift()
    {
    }

    /// <summary>
    /// Creates an active shift definition for a parking lot.
    /// </summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="name">The shift name.</param>
    /// <param name="startTime">The local Vietnam start time.</param>
    /// <param name="endTime">The local Vietnam end time.</param>
    /// <param name="breakMinutes">The unpaid break duration in minutes.</param>
    /// <param name="breakStartTime">The local Vietnam time the fixed break starts; the middle of the shift when null.</param>
    /// <param name="createdAt">The UTC creation timestamp.</param>
    /// <returns>A validated shift.</returns>
    public static Shift Create(
        Guid parkingLotId,
        string name,
        TimeOnly startTime,
        TimeOnly endTime,
        int breakMinutes,
        TimeOnly? breakStartTime,
        DateTimeOffset createdAt)
    {
        breakStartTime ??= DefaultBreakStart(startTime, endTime, breakMinutes);
        Validate(parkingLotId, name, startTime, endTime, breakMinutes, breakStartTime);

        return new Shift
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            Name = name.Trim(),
            StartTime = startTime,
            EndTime = endTime,
            BreakMinutes = breakMinutes,
            BreakStartTime = breakMinutes == 0 ? null : breakStartTime,
            IsActive = true,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    /// <summary>
    /// Updates the editable shift definition without changing existing assignment snapshots.
    /// </summary>
    /// <param name="name">The new shift name.</param>
    /// <param name="startTime">The new local Vietnam start time.</param>
    /// <param name="endTime">The new local Vietnam end time.</param>
    /// <param name="breakMinutes">The new unpaid break duration in minutes.</param>
    /// <param name="breakStartTime">The new local break start time (required when there is a break).</param>
    public void Update(string name, TimeOnly startTime, TimeOnly endTime, int breakMinutes, TimeOnly? breakStartTime)
    {
        breakStartTime ??= DefaultBreakStart(startTime, endTime, breakMinutes);
        Validate(ParkingLotId, name, startTime, endTime, breakMinutes, breakStartTime);
        Name = name.Trim();
        StartTime = startTime;
        EndTime = endTime;
        BreakMinutes = breakMinutes;
        BreakStartTime = breakMinutes == 0 ? null : breakStartTime;
    }

    /// <summary>
    /// Marks the shift definition as inactive.
    /// </summary>
    public void Deactivate()
    {
        IsActive = false;
    }

    /// <summary>
    /// Calculates a shift duration, treating an equal or earlier end time as overnight.
    /// </summary>
    /// <param name="startTime">The local start time.</param>
    /// <param name="endTime">The local end time.</param>
    /// <returns>The duration in whole minutes.</returns>
    private static int CalculateDurationMinutes(TimeOnly startTime, TimeOnly endTime)
    {
        return (int)CalculateDuration(startTime, endTime).TotalMinutes;
    }

    /// <summary>
    /// Calculates the exact duration of a shift within a 24-hour cycle.
    /// </summary>
    /// <param name="startTime">The local start time.</param>
    /// <param name="endTime">The local end time.</param>
    /// <returns>The exact duration.</returns>
    private static TimeSpan CalculateDuration(TimeOnly startTime, TimeOnly endTime)
    {
        var duration = endTime.ToTimeSpan() - startTime.ToTimeSpan();
        return duration <= TimeSpan.Zero ? duration + TimeSpan.FromDays(1) : duration;
    }

    /// <summary>
    /// The break start used when none is given: the middle of the shift, rounded down to 15 minutes.
    /// </summary>
    /// <param name="startTime">The shift start.</param>
    /// <param name="endTime">The shift end.</param>
    /// <param name="breakMinutes">The break duration.</param>
    /// <returns>The default break start, or null when there is no break.</returns>
    public static TimeOnly? DefaultBreakStart(TimeOnly startTime, TimeOnly endTime, int breakMinutes)
    {
        if (breakMinutes <= 0)
        {
            return null;
        }

        var free = (int)CalculateDuration(startTime, endTime).TotalMinutes - breakMinutes;
        return free <= 0 ? startTime : startTime.AddMinutes(free / 2 / 15 * 15);
    }

    /// <summary>
    /// Time from the shift start to a later local time, wrapping past midnight (0 when equal).
    /// </summary>
    /// <param name="startTime">The shift start.</param>
    /// <param name="time">A local time inside the shift.</param>
    /// <returns>The offset from the shift start.</returns>
    private static TimeSpan CalculateOffset(TimeOnly startTime, TimeOnly time)
    {
        var offset = time.ToTimeSpan() - startTime.ToTimeSpan();
        return offset < TimeSpan.Zero ? offset + TimeSpan.FromDays(1) : offset;
    }

    /// <summary>
    /// Validates the intrinsic shift invariants.
    /// </summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="name">The shift name.</param>
    /// <param name="startTime">The local start time.</param>
    /// <param name="endTime">The local end time.</param>
    /// <param name="breakMinutes">The break duration.</param>
    /// <param name="breakStartTime">The fixed break start.</param>
    private static void Validate(
        Guid parkingLotId,
        string name,
        TimeOnly startTime,
        TimeOnly endTime,
        int breakMinutes,
        TimeOnly? breakStartTime)
    {
        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Parking lot ID is required.", nameof(parkingLotId));
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 50)
        {
            throw new ArgumentException("Shift name must contain between 1 and 50 characters.", nameof(name));
        }

        var duration = CalculateDuration(startTime, endTime);
        if (duration < TimeSpan.FromHours(1) || duration > TimeSpan.FromHours(16))
        {
            throw new ArgumentException("Shift duration must be between 1 and 16 hours.", nameof(endTime));
        }

        if (breakMinutes is < 0 or > 180 || TimeSpan.FromMinutes(breakMinutes) >= duration)
        {
            throw new ArgumentException("Break minutes must be between 0 and 180 and shorter than the shift.", nameof(breakMinutes));
        }

        if (breakMinutes == 0)
        {
            return;
        }

        if (breakStartTime is not { } breakStart)
        {
            throw new ArgumentException("A shift with a break needs the break start time.", nameof(breakStartTime));
        }

        // The whole break must sit strictly inside the shift: after the start, ending no later than the end.
        var offset = CalculateOffset(startTime, breakStart);
        if (offset <= TimeSpan.Zero || offset + TimeSpan.FromMinutes(breakMinutes) > duration)
        {
            throw new ArgumentException("The break must fall inside the shift.", nameof(breakStartTime));
        }
    }
}
