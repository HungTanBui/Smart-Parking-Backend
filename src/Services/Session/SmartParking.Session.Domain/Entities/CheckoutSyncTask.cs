namespace SmartParking.Session.Domain.Entities;

/// <summary>
/// Persistent outbox task stored in the same transaction as check-out completion to guarantee
/// retryable convergence across Booking fee reconciliation, Booking reservation completion, and Parking slot release.
/// </summary>
public class CheckoutSyncTask
{
    private static readonly TimeSpan[] BackoffSchedule =
    [
        TimeSpan.FromSeconds(15),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromSeconds(60),
        TimeSpan.FromSeconds(120),
        TimeSpan.FromSeconds(300)
    ];

    /// <summary>Gets the unique identifier of the outbox sync record.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the associated completed parking session identifier.</summary>
    public Guid SessionId { get; private set; }

    /// <summary>Gets the parking lot identifier.</summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>Gets the occupied parking slot identifier.</summary>
    public Guid SlotId { get; private set; }

    /// <summary>Gets the occupied parking slot code.</summary>
    public string SlotCode { get; private set; } = string.Empty;

    /// <summary>Gets the entry license plate used for plate-guarded retryable slot release.</summary>
    public string EntryLicensePlate { get; private set; } = string.Empty;

    /// <summary>Gets the reservation or monthly subscription identifier associated with this check-out, if known.</summary>
    public Guid? ReservationId { get; private set; }

    /// <summary>Gets whether check-out fee must still be reconciled against Booking Service.</summary>
    public bool NeedsFeeReconciliation { get; private set; }

    /// <summary>Gets whether pending fee reconciliation has completed.</summary>
    public bool FeeReconciled { get; private set; }

    /// <summary>Gets whether Parking Service slot release must succeed before closing the task.</summary>
    public bool NeedsSlotRelease { get; private set; }

    /// <summary>Gets whether Parking Service slot release succeeded or was skipped safely.</summary>
    public bool SlotReleased { get; private set; }

    /// <summary>Gets whether Booking reservation completion must succeed before closing the task.</summary>
    public bool NeedsBookingCompletion { get; private set; }

    /// <summary>Gets whether Booking reservation completion succeeded or was skipped safely.</summary>
    public bool BookingCompleted { get; private set; }

    /// <summary>Gets whether Payment Service session fee recording must succeed before closing the task.</summary>
    public bool NeedsPaymentRecording { get; private set; }

    /// <summary>Gets whether Payment Service confirmed (or safely skipped) session fee recording.</summary>
    public bool PaymentRecorded { get; private set; }

    /// <summary>Gets the number of failed sync attempts.</summary>
    public int RetryCount { get; private set; }

    /// <summary>Gets the UTC timestamp after which the background worker should retry this task.</summary>
    public DateTime NextRetryAtUtc { get; private set; }

    /// <summary>Gets the most recent error encountered during synchronization, if any.</summary>
    public string? LastError { get; private set; }

    /// <summary>Gets the UTC creation timestamp of this sync task.</summary>
    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>Gets the UTC timestamp when all required synchronization steps completed.</summary>
    public DateTime? CompletedAtUtc { get; private set; }

    /// <summary>Gets whether every required sync step has finished.</summary>
    public bool IsFullySynced =>
        (!NeedsFeeReconciliation || FeeReconciled) &&
        (!NeedsSlotRelease || SlotReleased) &&
        (!NeedsBookingCompletion || BookingCompleted) &&
        (!NeedsPaymentRecording || PaymentRecorded);

    private CheckoutSyncTask() { }

    /// <summary>
    /// Creates a new <see cref="CheckoutSyncTask"/> for a check-out transaction.
    /// </summary>
    /// <param name="sessionId">Completed session identifier.</param>
    /// <param name="parkingLotId">Lot identifier.</param>
    /// <param name="slotId">Slot identifier.</param>
    /// <param name="slotCode">Slot code.</param>
    /// <param name="entryLicensePlate">Entry vehicle license plate.</param>
    /// <param name="reservationId">Optional linked or matched reservation identifier.</param>
    /// <param name="needsFeeReconciliation">Whether fee reconciliation with Booking is needed.</param>
    /// <param name="needsSlotRelease">Whether Parking slot release is needed.</param>
    /// <param name="needsBookingCompletion">Whether Booking reservation completion is needed.</param>
    /// <param name="createdAtUtc">Creation UTC timestamp.</param>
    /// <param name="needsPaymentRecording">Whether Payment Service fee recording is needed.</param>
    /// <param name="nextRetryAtUtc">Earliest time the worker may claim a task already being tried by check-out.</param>
    /// <returns>The initialized outbox task entity.</returns>
    public static CheckoutSyncTask Create(
        Guid sessionId,
        Guid parkingLotId,
        Guid slotId,
        string slotCode,
        string entryLicensePlate,
        Guid? reservationId,
        bool needsFeeReconciliation,
        bool needsSlotRelease,
        bool needsBookingCompletion,
        DateTime createdAtUtc,
        bool needsPaymentRecording = false,
        DateTime? nextRetryAtUtc = null)
    {
        return new CheckoutSyncTask
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            ParkingLotId = parkingLotId,
            SlotId = slotId,
            SlotCode = slotCode.Trim().ToUpperInvariant(),
            EntryLicensePlate = entryLicensePlate.Trim(),
            ReservationId = reservationId == Guid.Empty ? null : reservationId,
            NeedsFeeReconciliation = needsFeeReconciliation,
            FeeReconciled = !needsFeeReconciliation,
            NeedsSlotRelease = needsSlotRelease,
            SlotReleased = !needsSlotRelease,
            NeedsBookingCompletion = needsBookingCompletion,
            BookingCompleted = !needsBookingCompletion,
            NeedsPaymentRecording = needsPaymentRecording,
            PaymentRecorded = !needsPaymentRecording,
            RetryCount = 0,
            NextRetryAtUtc = nextRetryAtUtc ?? createdAtUtc,
            CreatedAtUtc = createdAtUtc,
            CompletedAtUtc = !needsFeeReconciliation && !needsSlotRelease && !needsBookingCompletion && !needsPaymentRecording
                ? createdAtUtc
                : null
        };
    }

    /// <summary>
    /// Binds a reservation identifier discovered during fee reconciliation.
    /// </summary>
    /// <param name="reservationId">Matched reservation identifier, or null when none exists.</param>
    public void SetReservationId(Guid? reservationId)
    {
        if (reservationId is { } id && id != Guid.Empty)
        {
            ReservationId = id;
        }
    }

    /// <summary>
    /// Records that fee reconciliation finished (whether a booking applied or walk-in fee was confirmed).
    /// </summary>
    public void MarkFeeReconciled()
    {
        FeeReconciled = true;
    }

    /// <summary>
    /// Skips Booking completion when reconciliation confirms no single-stay reservation needs closing
    /// (for example walk-in stays or monthly subscriptions).
    /// </summary>
    public void SkipBookingCompletion()
    {
        NeedsBookingCompletion = false;
        BookingCompleted = true;
    }

    /// <summary>
    /// Marks Parking slot release as completed.
    /// </summary>
    public void MarkSlotReleased()
    {
        SlotReleased = true;
    }

    /// <summary>
    /// Marks Booking reservation completion as completed.
    /// </summary>
    public void MarkBookingCompleted()
    {
        BookingCompleted = true;
    }

    /// <summary>
    /// Marks Payment Service fee recording as completed.
    /// </summary>
    public void MarkPaymentRecorded()
    {
        PaymentRecorded = true;
    }

    /// <summary>
    /// Skips Payment Service fee recording when no fee is due or when recording cannot be retried.
    /// </summary>
    public void SkipPaymentRecording()
    {
        NeedsPaymentRecording = false;
        PaymentRecorded = true;
    }

    /// <summary>
    /// Marks the overall sync task completed if every required step has finished.
    /// </summary>
    /// <param name="utcNow">Current UTC timestamp.</param>
    public void MarkAllCompleted(DateTime utcNow)
    {
        if (IsFullySynced)
        {
            CompletedAtUtc ??= utcNow;
            LastError = null;
        }
    }

    /// <summary>
    /// Records a transient sync failure and schedules the next retry with exponential backoff.
    /// </summary>
    /// <param name="error">Error summary to retain for diagnostics.</param>
    /// <param name="utcNow">Current UTC timestamp.</param>
    public void RecordFailure(string error, DateTime utcNow)
    {
        var delay = BackoffSchedule[Math.Min(RetryCount, BackoffSchedule.Length - 1)];
        RetryCount++;
        NextRetryAtUtc = utcNow.Add(delay);
        LastError = string.IsNullOrWhiteSpace(error)
            ? "Đồng bộ check-out thất bại tạm thời."
            : (error.Length > 500 ? error[..500] : error);
    }
}
