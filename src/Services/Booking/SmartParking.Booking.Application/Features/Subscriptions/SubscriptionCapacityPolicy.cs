using SmartParking.Booking.Application.Common.Options;

namespace SmartParking.Booking.Application.Features.Subscriptions;

/// <summary>
/// Centralizes monthly subscription capacity quota calculations per parking lot.
/// Enforces strict inequality: <c>occupiedCount / lotCapacity &lt; maxCapacityPercent / 100</c>.
/// </summary>
public static class SubscriptionCapacityPolicy
{
    /// <summary>
    /// Computes the maximum integer number of live monthly subscriptions allowed for a lot
    /// such that <c>count / lotCapacity &lt; maxCapacityPercent / 100</c>.
    /// Example: capacity 100 with 30% strict cap allows at most 29 subscriptions (29 / 100 = 0.29 &lt; 0.30).
    /// </summary>
    /// <param name="lotCapacity">Total usable slot capacity of the parking lot.</param>
    /// <param name="maxCapacityPercent">Configured exclusive percentage cap (default 30).</param>
    /// <returns>Maximum allowed concurrent monthly subscriptions (&gt;= 0).</returns>
    public static int CalculateMaxAllowedSubscriptions(
        int lotCapacity,
        int maxCapacityPercent = BookingOptions.DefaultMaxLotCapacityPercent)
    {
        if (lotCapacity <= 0 || maxCapacityPercent <= 0)
        {
            return 0;
        }

        var clampedPercent = Math.Clamp(maxCapacityPercent, 1, 100);
        var numerator = (long)lotCapacity * clampedPercent - 1;
        return numerator <= 0 ? 0 : (int)(numerator / 100);
    }

    /// <summary>
    /// Determines whether adding one more live subscription on top of <paramref name="currentOccupiedCount"/>
    /// would violate the strict capacity cap (&lt; <paramref name="maxCapacityPercent"/>%).
    /// </summary>
    /// <param name="currentOccupiedCount">Count of live (active + unexpired pending) subscriptions at the lot.</param>
    /// <param name="lotCapacity">Total usable slot capacity of the parking lot.</param>
    /// <param name="maxCapacityPercent">Configured exclusive percentage cap (default 30).</param>
    /// <returns>True if adding one more subscription would reach or exceed the threshold.</returns>
    public static bool WouldExceedLimit(
        int currentOccupiedCount,
        int lotCapacity,
        int maxCapacityPercent = BookingOptions.DefaultMaxLotCapacityPercent)
    {
        if (lotCapacity <= 0 || maxCapacityPercent <= 0)
        {
            return true;
        }

        var clampedPercent = Math.Clamp(maxCapacityPercent, 1, 100);
        return (long)(currentOccupiedCount + 1) * 100 >= (long)lotCapacity * clampedPercent;
    }

    /// <summary>
    /// Computes the remaining monthly subscription slots available before hitting the strict threshold.
    /// </summary>
    /// <param name="currentOccupiedCount">Count of live (active + unexpired pending) subscriptions at the lot.</param>
    /// <param name="lotCapacity">Total usable slot capacity of the parking lot.</param>
    /// <param name="maxCapacityPercent">Configured exclusive percentage cap (default 30).</param>
    /// <returns>Remaining quota (&gt;= 0).</returns>
    public static int CalculateRemainingQuota(
        int currentOccupiedCount,
        int lotCapacity,
        int maxCapacityPercent = BookingOptions.DefaultMaxLotCapacityPercent)
    {
        var maxAllowed = CalculateMaxAllowedSubscriptions(lotCapacity, maxCapacityPercent);
        return Math.Max(0, maxAllowed - Math.Max(0, currentOccupiedCount));
    }
}
