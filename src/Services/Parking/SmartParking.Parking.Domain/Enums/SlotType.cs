namespace SmartParking.Parking.Domain.Enums;

/// <summary>
/// Slot type. The numeric values are read by the 3D viewer: never renumber, only append.
/// </summary>
public enum SlotType : byte
{
    Standard = 0,
    EV = 3
}

/// <summary>
/// Normalization helpers for legacy persisted <see cref="SlotType"/> values.
/// </summary>
public static class SlotTypeExtensions
{
    /// <summary>
    /// Normalizes any unsupported or legacy <see cref="SlotType"/> byte value (such as VIP, Handicap, or SubscriptionOnly) to <see cref="SlotType.Standard"/>.
    /// </summary>
    /// <param name="slotType">Raw slot type value.</param>
    /// <returns><see cref="SlotType.EV"/> if EV; otherwise <see cref="SlotType.Standard"/>.</returns>
    public static SlotType Normalize(this SlotType slotType) =>
        slotType == SlotType.EV ? SlotType.EV : SlotType.Standard;
}
