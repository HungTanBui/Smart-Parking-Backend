using System.Text.RegularExpressions;
using SmartParking.Booking.Application.Interfaces;

namespace SmartParking.Booking.Application.Common;

/// <summary>Applies Parking's live slot status and vehicle-slot compatibility rules to availability searches, reservations, and hold reassignments.</summary>
internal static class SlotBookingEligibility
{
    private static readonly Regex EvWordRegex = new(@"\bev\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Blocks occupied and out-of-service slots for every window. A current reservation hold
    /// only blocks immediate bookings here. The caller checks reservation overlaps for all windows.
    /// </summary>
    /// <param name="slot">The slot and its current status from Parking.</param>
    /// <param name="startsSoon">Whether the booking starts within the physical hold window.</param>
    /// <returns>Whether the slot is eligible before checking reservation overlaps.</returns>
    internal static bool CanReserve(BookableSlotInfo slot, bool startsSoon) =>
        slot.SlotId != Guid.Empty &&
        slot.IsActive &&
        !string.Equals(slot.CurrentStatus, "Occupied", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(slot.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(slot.CurrentStatus, "Unavailable", StringComparison.OrdinalIgnoreCase) &&
        (!startsSoon || string.Equals(slot.CurrentStatus, "Available", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Determines whether the specified vehicle type represents an electric vehicle (EV).
    /// </summary>
    /// <param name="vehicleType">Normalized or user-provided vehicle type string.</param>
    /// <returns><c>true</c> if the vehicle is an EV; otherwise <c>false</c>.</returns>
    internal static bool IsEvVehicle(string? vehicleType)
    {
        if (string.IsNullOrWhiteSpace(vehicleType))
        {
            return false;
        }

        var normalized = vehicleType.Trim().ToLowerInvariant();
        return normalized is "ev" or "electric" or "electric_car" or "car_ev" or "hybrid" or "xe điện" ||
               normalized.Contains("electric", StringComparison.Ordinal) ||
               normalized.Contains("hybrid", StringComparison.Ordinal) ||
               normalized.Contains("điện", StringComparison.Ordinal) ||
               EvWordRegex.IsMatch(normalized);
    }

    /// <summary>
    /// Determines whether the specified vehicle type represents an accessibility/handicap vehicle.
    /// </summary>
    /// <param name="vehicleType">Normalized or user-provided vehicle type string.</param>
    /// <returns><c>true</c> if accessible/handicap; otherwise <c>false</c>.</returns>
    internal static bool IsHandicapVehicle(string? vehicleType)
    {
        if (string.IsNullOrWhiteSpace(vehicleType))
        {
            return false;
        }

        var normalized = vehicleType.Trim().ToLowerInvariant();
        return normalized is "handicap" or "disabled" or "accessible";
    }

    /// <summary>
    /// Determines whether a user manually selecting a specific slot is compatible with that slot's type.
    /// </summary>
    /// <param name="slotType">Slot type reported by Parking (e.g., Standard, EV, VIP, Handicap, SubscriptionOnly).</param>
    /// <param name="vehicleType">Customer vehicle type (e.g., car4, ev, handicap).</param>
    /// <param name="isMonthly">Whether the reservation is a monthly subscription booking.</param>
    /// <returns><c>true</c> when the slot can be manually reserved for this vehicle/booking; otherwise <c>false</c>.</returns>
    internal static bool IsCompatibleForManualSelection(string? slotType, string? vehicleType, bool isMonthly = false)
    {
        var normalizedSlot = (slotType ?? "Standard").Trim().ToLowerInvariant();
        return normalizedSlot switch
        {
            "subscriptiononly" or "subscription" or "subscription_only" => isMonthly,
            "ev" or "electric" => IsEvVehicle(vehicleType),
            "handicap" or "accessible" or "disabled" => IsHandicapVehicle(vehicleType),
            _ => true
        };
    }

    /// <summary>
    /// Determines whether a slot may be automatically assigned or reassigned to a reservation when the
    /// customer did not specifically request a specialized bay.
    /// </summary>
    /// <param name="slotType">Slot type reported by Parking.</param>
    /// <param name="vehicleType">Customer vehicle type.</param>
    /// <param name="isMonthly">Whether the reservation is a monthly subscription booking.</param>
    /// <returns><c>true</c> if suitable for automatic selection or reassignment; otherwise <c>false</c>.</returns>
    internal static bool IsCompatibleForAutoAssign(string? slotType, string? vehicleType, bool isMonthly = false)
    {
        if (!IsCompatibleForManualSelection(slotType, vehicleType, isMonthly))
        {
            return false;
        }

        var normalizedSlot = (slotType ?? "Standard").Trim().ToLowerInvariant();
        if (normalizedSlot == "vip")
        {
            return string.Equals(vehicleType?.Trim(), "vip", StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    /// <summary>
    /// Computes sort priority when selecting an automatic or fallback slot (lower value is preferred).
    /// EV vehicles prefer EV chargers first and fall back to standard bays; regular vehicles prefer standard bays.
    /// </summary>
    /// <param name="slotType">Candidate slot type.</param>
    /// <param name="vehicleType">Target vehicle type.</param>
    /// <returns>Zero-based sort priority rank.</returns>
    internal static int AutoAssignPriority(string? slotType, string? vehicleType)
    {
        var normalizedSlot = (slotType ?? "Standard").Trim().ToLowerInvariant();
        if (IsEvVehicle(vehicleType))
        {
            return normalizedSlot is "ev" or "electric" ? 0
                : normalizedSlot is "" or "standard" or "car" or "car4" or "car4to7" ? 1
                : 2;
        }

        return normalizedSlot is "" or "standard" or "car" or "car4" or "car4to7" ? 0 : 1;
    }
}
