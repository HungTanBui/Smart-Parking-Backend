namespace SmartParking.Booking.Application.Common.Options;

/// <summary>
/// Booking behaviour switches, read from the <c>Booking</c> configuration section
/// (env <c>BOOKING_REQUIRE_POLICY_CONSENT</c> maps to <c>Booking:RequirePolicyConsent</c>).
/// </summary>
public sealed class BookingOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Booking";

    /// <summary>
    /// When true (default), a pending reservation is refused until the customer has accepted the lot's parking
    /// policy in force. When false, Parking is not asked and reservations behave as before the policy feature.
    /// </summary>
    public bool RequirePolicyConsent { get; init; } = true;
}
