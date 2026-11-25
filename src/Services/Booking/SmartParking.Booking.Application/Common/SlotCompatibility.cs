namespace SmartParking.Booking.Application.Common;

/// <summary>
/// Compatibility rules between parking slot types (<c>Standard</c>, <c>EV</c>) and vehicle engine types
/// (<c>gas/oil</c>, <c>ev</c>, <c>hybrid</c>). Hybrid vehicles have both gas and EV privileges.
/// </summary>
public static class SlotCompatibility
{
    /// <summary>
    /// Determines whether the specified slot type represents an EV charging slot.
    /// </summary>
    /// <param name="slotType">Slot type string returned by the Parking service.</param>
    /// <returns><c>true</c> if the slot type is EV; otherwise <c>false</c>.</returns>
    public static bool IsEvSlot(string? slotType) =>
        string.Equals(slotType?.Trim(), "EV", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Determines whether the vehicle engine type is eligible to park in an EV charging bay (<c>ev</c> or <c>hybrid</c>).
    /// </summary>
    /// <param name="engineType">Vehicle engine type string returned by the Vehicle service.</param>
    /// <returns><c>true</c> for EV and Hybrid vehicles; otherwise <c>false</c>.</returns>
    public static bool CanUseEvSlot(string? engineType)
    {
        if (string.IsNullOrWhiteSpace(engineType))
        {
            return false;
        }

        return engineType.Trim().ToLowerInvariant() is "ev" or "electric" or "hybrid";
    }

    /// <summary>
    /// Determines whether a vehicle with <paramref name="engineType"/> may book a slot of type <paramref name="slotType"/>.
    /// Standard slots accept all engine types (<c>gas/oil</c>, <c>ev</c>, <c>hybrid</c>); EV slots accept only <c>ev</c> and <c>hybrid</c>.
    /// </summary>
    /// <param name="slotType">Target slot type string.</param>
    /// <param name="engineType">Vehicle engine type string.</param>
    /// <returns><c>true</c> if the combination is allowed; otherwise <c>false</c>.</returns>
    public static bool IsCompatible(string? slotType, string? engineType) =>
        !IsEvSlot(slotType) || CanUseEvSlot(engineType);
}
