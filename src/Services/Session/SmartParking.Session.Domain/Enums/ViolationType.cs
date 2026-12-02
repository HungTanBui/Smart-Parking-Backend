namespace SmartParking.Session.Domain.Enums;

/// <summary>Classifies the cause of a parking slot violation requiring relocation to a penalty zone.</summary>
public enum ViolationType
{
    /// <summary>Vehicle parked in a slot other than the one assigned to its session.</summary>
    WrongSlot = 1,

    /// <summary>Vehicle remained parked past its reservation's booked end time.</summary>
    Overstay = 2
}
