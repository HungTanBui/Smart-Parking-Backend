using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Domain.Interfaces;

/// <summary>
/// Minimal subscription or subscription-order metadata returned for payment revenue attribution.
/// </summary>
/// <param name="ReferenceId">Subscription ID or SubscriptionOrder ID.</param>
/// <param name="PlateNumber">Registered vehicle license plate.</param>
/// <param name="VehicleType">Vehicle category or engine type code.</param>
/// <param name="OrderType">Order type (<c>Registration</c> or <c>Renewal</c>) when referencing a <see cref="SubscriptionOrder"/>.</param>
public sealed record LotSubscriptionReferenceMetadata(
    Guid ReferenceId,
    string PlateNumber,
    string VehicleType,
    SubscriptionOrderType? OrderType);

/// <summary>
/// Repository contract for managing <see cref="MonthlySubscription"/> and <see cref="SubscriptionOrder"/> aggregates.
/// </summary>
public interface IMonthlySubscriptionRepository
{
    /// <summary>
    /// Retrieves a monthly subscription by its ID, including its orders.
    /// </summary>
    /// <param name="id">Subscription identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The subscription or null if not found.</returns>
    Task<MonthlySubscription?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a subscription order by its ID, including its parent <see cref="MonthlySubscription"/>.
    /// </summary>
    /// <param name="orderId">Order identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The order or null if not found.</returns>
    Task<SubscriptionOrder?> GetOrderByIdAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a paginated list of subscriptions owned by a user.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated items and total count.</returns>
    Task<(IReadOnlyList<MonthlySubscription> Items, int TotalCount)> GetByUserIdAsync(
        Guid userId,
        SubscriptionStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the user currently has an unexpired pending subscription order.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if an unexpired pending order exists.</returns>
    Task<bool> HasActivePendingOrderByUserAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a fixed slot is already occupied by another live (unexpired Pending or Active) subscription overlapping [startUtc, endUtc).
    /// </summary>
    /// <param name="slotId">Slot identifier.</param>
    /// <param name="startUtc">Window start (UTC).</param>
    /// <param name="endUtc">Window end (UTC).</param>
    /// <param name="excludeSubscriptionId">Optional subscription ID to exclude (e.g. during renewal).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if an overlap exists.</returns>
    Task<bool> HasOverlappingFixedSlotAsync(
        Guid slotId,
        DateTime startUtc,
        DateTime endUtc,
        Guid? excludeSubscriptionId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a license plate already has a live (unexpired Pending or Active) subscription at the lot overlapping [startUtc, endUtc).
    /// </summary>
    /// <param name="plateNumber">License plate number.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="startUtc">Window start (UTC).</param>
    /// <param name="endUtc">Window end (UTC).</param>
    /// <param name="excludeSubscriptionId">Optional subscription ID to exclude.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if an overlap exists.</returns>
    Task<bool> HasOverlappingPlateAtLotAsync(
        string plateNumber,
        Guid parkingLotId,
        DateTime startUtc,
        DateTime endUtc,
        Guid? excludeSubscriptionId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns slot IDs in a lot that are locked by live Fixed subscriptions overlapping [startUtc, endUtc).
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="startUtc">Window start (UTC).</param>
    /// <param name="endUtc">Window end (UTC).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Set of busy fixed slot IDs.</returns>
    Task<IReadOnlySet<Guid>> GetBusyFixedSlotIdsAsync(
        Guid lotId,
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts live Random subscriptions in a lot overlapping [startUtc, endUtc).
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="startUtc">Window start (UTC).</param>
    /// <param name="endUtc">Window end (UTC).</param>
    /// <param name="excludeSubscriptionId">Optional subscription ID to exclude.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Count of overlapping Random subscriptions.</returns>
    Task<int> CountOverlappingRandomSubscriptionsAsync(
        Guid lotId,
        DateTime startUtc,
        DateTime endUtc,
        Guid? excludeSubscriptionId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an active subscription for a license plate at a parking lot at <paramref name="atUtc"/> (for gate check-in/check-out).
    /// </summary>
    /// <param name="plateNumber">License plate number.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="atUtc">Timestamp to check (UTC).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching active subscription or null.</returns>
    Task<MonthlySubscription?> GetActiveForPlateAtLotAsync(
        string plateNumber,
        Guid parkingLotId,
        DateTime atUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a plate currently has any live (unexpired Pending or Active) subscription at any lot.
    /// </summary>
    /// <param name="plateNumber">License plate number.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if an active/pending subscription exists.</returns>
    Task<bool> HasActiveSubscriptionForPlateAsync(
        string plateNumber,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves pending subscription orders whose hold has expired on or before <paramref name="cutoffUtc"/>.
    /// </summary>
    /// <param name="cutoffUtc">Cutoff timestamp (UTC).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of expired pending orders with their parent subscriptions.</returns>
    Task<IReadOnlyList<SubscriptionOrder>> GetExpiredPendingOrdersAsync(
        DateTime cutoffUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a bounded batch of pending subscription orders whose hold has expired on or before <paramref name="cutoffUtc"/>.
    /// </summary>
    /// <param name="cutoffUtc">Cutoff timestamp (UTC).</param>
    /// <param name="limit">Maximum number of rows to load in this batch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered batch of expired pending orders with their parent subscriptions.</returns>
    Task<IReadOnlyList<SubscriptionOrder>> GetExpiredPendingOrdersAsync(
        DateTime cutoffUtc,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves active subscriptions whose <see cref="MonthlySubscription.EndDate"/> is on or before <paramref name="nowUtc"/>.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of ended active subscriptions.</returns>
    Task<IReadOnlyList<MonthlySubscription>> GetExpiredActiveSubscriptionsAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a bounded batch of active subscriptions whose <see cref="MonthlySubscription.EndDate"/> is on or before <paramref name="nowUtc"/>.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="limit">Maximum number of rows to load in this batch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered batch of ended active subscriptions.</returns>
    Task<IReadOnlyList<MonthlySubscription>> GetExpiredActiveSubscriptionsAsync(
        DateTime nowUtc,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new monthly subscription to the repository.
    /// </summary>
    /// <param name="subscription">Subscription entity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddAsync(MonthlySubscription subscription, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new subscription order to the repository.
    /// </summary>
    /// <param name="order">Order entity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddOrderAsync(SubscriptionOrder order, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a subscription entity as modified.
    /// </summary>
    /// <param name="subscription">Subscription entity.</param>
    void Update(MonthlySubscription subscription);

    /// <summary>
    /// Marks a subscription order entity as modified.
    /// </summary>
    /// <param name="order">Order entity.</param>
    void UpdateOrder(SubscriptionOrder order);

    /// <summary>
    /// Counts distinct live monthly subscriptions (Fixed or Random; active and unexpired, pending registration holds,
    /// or expired subscriptions with an unexpired pending renewal hold) in a lot overlapping [startUtc, endUtc).
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="startUtc">Window start (UTC).</param>
    /// <param name="endUtc">Window end (UTC).</param>
    /// <param name="nowUtc">Current UTC timestamp used to ignore lapsed holds or ended periods.</param>
    /// <param name="excludeSubscriptionId">Optional subscription ID to exclude (e.g. during renewal).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Count of overlapping live subscriptions occupying lot quota.</returns>
    Task<int> CountOverlappingLiveSubscriptionsAsync(
        Guid lotId,
        DateTime startUtc,
        DateTime endUtc,
        DateTime nowUtc,
        Guid? excludeSubscriptionId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the user has a lapsed pending subscription order waiting for expiration cleanup.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if at least one pending order for the user has elapsed its hold window.</returns>
    Task<bool> HasLapsedPendingOrderByUserAsync(
        Guid userId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves active subscriptions whose validity period ends within (<paramref name="nowUtc"/>, <paramref name="windowEndUtc"/>]
    /// and which have not yet been reminded for the current period at <paramref name="reminderDaysBefore"/> days before expiry.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="windowEndUtc">Upper bound of the reminder window (UTC).</param>
    /// <param name="reminderDaysBefore">Configured lead-time days before expiry.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Candidate subscriptions with orders loaded.</returns>
    Task<IReadOnlyList<MonthlySubscription>> GetExpiringActiveSubscriptionsForReminderAsync(
        DateTime nowUtc,
        DateTime windowEndUtc,
        int reminderDaysBefore,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether another live subscription already covers the continuation after <paramref name="periodEndUtc"/>
    /// for the same plate and parking lot.
    /// </summary>
    /// <param name="subscriptionId">Current subscription ID to exclude.</param>
    /// <param name="plateNumber">Normalized license plate number.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="periodEndUtc">Current subscription validity end time (UTC).</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if a follow-on subscription already exists.</returns>
    Task<bool> HasContinuationSubscriptionAsync(
        Guid subscriptionId,
        string plateNumber,
        Guid parkingLotId,
        DateTime periodEndUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Gets subscription and order reference metadata (plate, vehicle type, order type) for a lot.</summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Distinct <see cref="LotSubscriptionReferenceMetadata"/> items for the lot.</returns>
    Task<IReadOnlyList<LotSubscriptionReferenceMetadata>> GetLotOrderReferenceMetadataAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default);
}
