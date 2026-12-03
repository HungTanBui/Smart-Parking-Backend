namespace SmartParking.Session.Domain.Enums;

/// <summary>Lifecycle status of a wrong-slot parking violation and its relocation to a penalty zone.</summary>
public enum ViolationRelocationStatus
{
    /// <summary>Staff reported the wrong-slot parking and a penalty slot is held awaiting physical relocation.</summary>
    PendingRelocation = 1,

    /// <summary>Staff confirmed the vehicle has been relocated to the assigned penalty slot.</summary>
    Relocated = 2,

    /// <summary>Staff cancelled the report before relocation completed and the penalty hold was released.</summary>
    Cancelled = 3,

    /// <summary>The release operation was recorded and can be retried with the same identifier.</summary>
    PendingSlotRelease = 4,

    /// <summary>The assigned slot was released and the parking violation was recorded.</summary>
    Penalized = 5
}
