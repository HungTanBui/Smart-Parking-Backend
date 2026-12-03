namespace SmartParking.Workforce.Domain.Enums;

/// <summary>Why a scheduled shift was left without an assigned staff member.</summary>
public enum VacancyReason
{
    /// <summary>The assigned staff member's leave request was approved.</summary>
    Leave = 0,

    /// <summary>The manager removed the assignment while keeping the shift open as a vacancy.</summary>
    Removed = 1
}

/// <summary>Lifecycle state of a shift vacancy.</summary>
public enum VacancyStatus
{
    /// <summary>Still needs another staff member to be assigned.</summary>
    Open = 0,

    /// <summary>A replacement staff member was assigned to cover the shift.</summary>
    Filled = 1,

    /// <summary>The manager dismissed the vacancy because no replacement is needed.</summary>
    Dismissed = 2
}
