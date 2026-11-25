namespace SmartParking.Parking.Domain.Enums;

/// <summary>Days of the week a peak window applies to (Vietnam calendar), as bit flags.</summary>
[Flags]
public enum PeakDays
{
    None = 0,
    Monday = 1,
    Tuesday = 2,
    Wednesday = 4,
    Thursday = 8,
    Friday = 16,
    Saturday = 32,
    Sunday = 64,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekend = Saturday | Sunday,
    All = Weekdays | Weekend
}
