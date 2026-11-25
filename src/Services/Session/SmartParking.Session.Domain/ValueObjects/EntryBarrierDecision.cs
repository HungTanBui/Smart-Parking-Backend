namespace SmartParking.Session.Domain.ValueObjects;

/// <summary>
/// Reason why the entry barrier was automatically opened.
/// </summary>
public enum BarrierTriggerReason
{
    /// <summary>Barrier remains closed; manual operator review is required.</summary>
    None = 0,

    /// <summary>Plate recognition confidence strictly exceeded 90%.</summary>
    HighConfidence = 1,

    /// <summary>Recognized license plate matched an active confirmed booking for the lot.</summary>
    BookingMatched = 2,

    /// <summary>Both confidence &gt; 90% and an active confirmed booking matched.</summary>
    HighConfidenceAndBookingMatched = 3
}

/// <summary>
/// Pure domain decision for US-5.2 automatic entry barrier opening.
/// </summary>
/// <param name="ShouldOpen">True when the entry barrier should open automatically.</param>
/// <param name="Reason">The rule that triggered automatic opening.</param>
public sealed record EntryBarrierDecision(bool ShouldOpen, BarrierTriggerReason Reason)
{
    /// <summary>
    /// Minimum plate recognition confidence percentage (exclusive) required to auto-open the barrier.
    /// </summary>
    public const double AutoOpenConfidenceThreshold = 90.0;

    /// <summary>
    /// Evaluates whether the entry barrier should open automatically for a scanned vehicle.
    /// Opens when the vehicle has no active session and either confidence &gt; 90% (or decision-only auto-accept
    /// when no numeric score was supplied), with a slot available, or an active booking matches.
    /// </summary>
    /// <param name="confidencePercent">Plate recognition confidence percentage (0-100), or 0 when unavailable.</param>
    /// <param name="hasMatchingBooking">True if the plate matches an active confirmed booking in the lot.</param>
    /// <param name="hasActiveSession">True if the vehicle already has an active parking session.</param>
    /// <param name="isSlotAvailable">True if a free slot is available in the lot for walk-ins (US-5.5).</param>
    /// <param name="autoAccepted">Decision-only acceptance flag used when Vision omits numeric confidence.</param>
    /// <returns>An <see cref="EntryBarrierDecision"/> describing whether to open and why.</returns>
    public static EntryBarrierDecision Evaluate(
        double confidencePercent,
        bool hasMatchingBooking,
        bool hasActiveSession,
        bool isSlotAvailable = true,
        bool autoAccepted = false)
    {
        if (hasActiveSession)
        {
            return new EntryBarrierDecision(false, BarrierTriggerReason.None);
        }

        if (!hasMatchingBooking && !isSlotAvailable)
        {
            return new EntryBarrierDecision(false, BarrierTriggerReason.None);
        }

        var isHighConfidence = confidencePercent > AutoOpenConfidenceThreshold ||
            (confidencePercent <= 0 && autoAccepted);

        return (isHighConfidence, hasMatchingBooking) switch
        {
            (true, true) => new EntryBarrierDecision(true, BarrierTriggerReason.HighConfidenceAndBookingMatched),
            (true, false) => new EntryBarrierDecision(true, BarrierTriggerReason.HighConfidence),
            (false, true) => new EntryBarrierDecision(true, BarrierTriggerReason.BookingMatched),
            _ => new EntryBarrierDecision(false, BarrierTriggerReason.None)
        };
    }
}
