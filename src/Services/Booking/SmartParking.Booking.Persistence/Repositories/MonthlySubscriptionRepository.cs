using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;
using SmartParking.Booking.Persistence.Context;

namespace SmartParking.Booking.Persistence.Repositories;

/// <summary>
/// EF Core repository implementation for <see cref="MonthlySubscription"/> and <see cref="SubscriptionOrder"/>.
/// </summary>
public class MonthlySubscriptionRepository : IMonthlySubscriptionRepository
{
    private readonly BookingDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="MonthlySubscriptionRepository"/>.
    /// </summary>
    /// <param name="context">Booking database context.</param>
    public MonthlySubscriptionRepository(BookingDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc/>
    public async Task<MonthlySubscription?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.MonthlySubscriptions
            .Include(x => x.Orders)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<SubscriptionOrder?> GetOrderByIdAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        return await _context.SubscriptionOrders
            .Include(o => o.MonthlySubscription)
                .ThenInclude(s => s.Orders)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<MonthlySubscription> Items, int TotalCount)> GetByUserIdAsync(
        Guid userId,
        SubscriptionStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _context.MonthlySubscriptions
            .Include(x => x.Orders)
            .Where(x => x.UserId == userId);

        if (status.HasValue)
        {
            query = query.Where(x => x.Status == status.Value);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    /// <inheritdoc/>
    public async Task<bool> HasActivePendingOrderByUserAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        return await _context.SubscriptionOrders
            .AnyAsync(o => o.UserId == userId
                        && o.Status == SubscriptionOrderStatus.Pending
                        && o.HoldExpiresAt > nowUtc, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> HasOverlappingFixedSlotAsync(
        Guid slotId,
        DateTime startUtc,
        DateTime endUtc,
        Guid? excludeSubscriptionId = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        return await _context.MonthlySubscriptions
            .AnyAsync(x => x.PlanType == SubscriptionPlanType.Fixed
                        && x.SlotId == slotId
                        && (!excludeSubscriptionId.HasValue || x.Id != excludeSubscriptionId.Value)
                        && (x.Status == SubscriptionStatus.Active ||
                            (x.Status == SubscriptionStatus.Pending && x.HoldExpiresAt > now))
                        && x.StartDate < endUtc
                        && x.EndDate > startUtc, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> HasOverlappingPlateAtLotAsync(
        string plateNumber,
        Guid parkingLotId,
        DateTime startUtc,
        DateTime endUtc,
        Guid? excludeSubscriptionId = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = plateNumber.Trim().ToUpperInvariant();
        var now = DateTime.UtcNow;
        return await _context.MonthlySubscriptions
            .AnyAsync(x => x.ParkingLotId == parkingLotId
                        && x.PlateNumber == normalized
                        && (!excludeSubscriptionId.HasValue || x.Id != excludeSubscriptionId.Value)
                        && ((x.Status == SubscriptionStatus.Active && x.EndDate > now) ||
                            (x.Status == SubscriptionStatus.Pending && x.HoldExpiresAt > now))
                        && x.StartDate < endUtc
                        && x.EndDate > startUtc, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlySet<Guid>> GetBusyFixedSlotIdsAsync(
        Guid lotId,
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var ids = await _context.MonthlySubscriptions
            .Where(x => x.ParkingLotId == lotId
                     && x.PlanType == SubscriptionPlanType.Fixed
                     && x.SlotId.HasValue
                     && ((x.Status == SubscriptionStatus.Active && x.EndDate > now) ||
                         (x.Status == SubscriptionStatus.Pending && x.HoldExpiresAt > now))
                     && x.StartDate < endUtc
                     && x.EndDate > startUtc)
            .Select(x => x.SlotId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        return ids.ToHashSet();
    }

    /// <inheritdoc/>
    public async Task<int> CountOverlappingRandomSubscriptionsAsync(
        Guid lotId,
        DateTime startUtc,
        DateTime endUtc,
        Guid? excludeSubscriptionId = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        return await _context.MonthlySubscriptions
            .CountAsync(x => x.ParkingLotId == lotId
                          && x.PlanType == SubscriptionPlanType.Random
                          && (!excludeSubscriptionId.HasValue || x.Id != excludeSubscriptionId.Value)
                          && ((x.Status == SubscriptionStatus.Active && x.EndDate > now) ||
                              (x.Status == SubscriptionStatus.Pending && x.HoldExpiresAt > now))
                          && x.StartDate < endUtc
                          && x.EndDate > startUtc, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int> CountOverlappingLiveSubscriptionsAsync(
        Guid lotId,
        DateTime startUtc,
        DateTime endUtc,
        DateTime nowUtc,
        Guid? excludeSubscriptionId = null,
        CancellationToken cancellationToken = default)
    {
        return await _context.MonthlySubscriptions
            .CountAsync(x => x.ParkingLotId == lotId
                          && (!excludeSubscriptionId.HasValue || x.Id != excludeSubscriptionId.Value)
                          && (
                              // Active subscription not yet ended and overlapping [startUtc, endUtc)
                              (x.Status == SubscriptionStatus.Active
                               && x.EndDate > nowUtc
                               && x.StartDate < endUtc
                               && x.EndDate > startUtc)
                              // Unexpired pending registration hold overlapping [startUtc, endUtc)
                              || (x.Status == SubscriptionStatus.Pending
                                  && x.HoldExpiresAt > nowUtc
                                  && x.StartDate < endUtc
                                  && x.EndDate > startUtc)
                              // Expired subscription currently holding an unexpired pending renewal order
                              || (x.Status == SubscriptionStatus.Expired
                                  && nowUtc < endUtc
                                  && x.Orders.Any(o => o.OrderType == SubscriptionOrderType.Renewal
                                                    && o.Status == SubscriptionOrderStatus.Pending
                                                    && o.HoldExpiresAt > nowUtc
                                                    && o.NewEndDate > startUtc))
                          ),
                cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> HasLapsedPendingOrderByUserAsync(
        Guid userId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        return await _context.SubscriptionOrders
            .AnyAsync(o => o.UserId == userId
                        && o.Status == SubscriptionOrderStatus.Pending
                        && o.HoldExpiresAt <= nowUtc, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MonthlySubscription>> GetExpiringActiveSubscriptionsForReminderAsync(
        DateTime nowUtc,
        DateTime windowEndUtc,
        int reminderDaysBefore,
        CancellationToken cancellationToken = default)
    {
        return await _context.MonthlySubscriptions
            .Include(x => x.Orders)
            .Where(x => x.Status == SubscriptionStatus.Active
                     && x.EndDate > nowUtc
                     && x.EndDate <= windowEndUtc
                     && (!x.LastExpiryReminderPeriodEndUtc.HasValue
                         || x.LastExpiryReminderPeriodEndUtc.Value != x.EndDate
                         || x.LastExpiryReminderDays != reminderDaysBefore)
                     && !x.Orders.Any(o => o.OrderType == SubscriptionOrderType.Renewal
                                        && ((o.Status == SubscriptionOrderStatus.Paid && o.NewEndDate > x.EndDate)
                                            || (o.Status == SubscriptionOrderStatus.Pending && o.HoldExpiresAt > nowUtc))))
            .OrderBy(x => x.EndDate)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> HasContinuationSubscriptionAsync(
        Guid subscriptionId,
        string plateNumber,
        Guid parkingLotId,
        DateTime periodEndUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var normalized = plateNumber.Trim().ToUpperInvariant();
        var windowToleranceStart = periodEndUtc.AddDays(-1);
        return await _context.MonthlySubscriptions
            .AnyAsync(x => x.Id != subscriptionId
                        && x.ParkingLotId == parkingLotId
                        && x.PlateNumber == normalized
                        && x.EndDate > periodEndUtc
                        && x.StartDate >= windowToleranceStart
                        && x.StartDate <= periodEndUtc.AddDays(1)
                        && ((x.Status == SubscriptionStatus.Active && x.EndDate > nowUtc)
                            || (x.Status == SubscriptionStatus.Pending && x.HoldExpiresAt > nowUtc)),
                cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<MonthlySubscription?> GetActiveForPlateAtLotAsync(
        string plateNumber,
        Guid parkingLotId,
        DateTime atUtc,
        CancellationToken cancellationToken = default)
    {
        var normalized = plateNumber.Trim().ToUpperInvariant();
        return await _context.MonthlySubscriptions
            .Where(x => x.ParkingLotId == parkingLotId
                     && x.PlateNumber == normalized
                     && x.Status == SubscriptionStatus.Active
                     && x.StartDate <= atUtc
                     && x.EndDate > atUtc)
            .OrderByDescending(x => x.EndDate)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> HasActiveSubscriptionForPlateAsync(
        string plateNumber,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var normalized = plateNumber.Trim().ToUpperInvariant();
        return await _context.MonthlySubscriptions
            .AnyAsync(x => x.PlateNumber == normalized
                        && ((x.Status == SubscriptionStatus.Active && x.EndDate > nowUtc)
                            || (x.Status == SubscriptionStatus.Pending && x.HoldExpiresAt > nowUtc)),
                cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SubscriptionOrder>> GetExpiredPendingOrdersAsync(
        DateTime cutoffUtc,
        CancellationToken cancellationToken = default)
    {
        return await _context.SubscriptionOrders
            .Include(o => o.MonthlySubscription)
            .Where(o => o.Status == SubscriptionOrderStatus.Pending && o.HoldExpiresAt <= cutoffUtc)
            .OrderBy(o => o.HoldExpiresAt)
            .ThenBy(o => o.Id)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SubscriptionOrder>> GetExpiredPendingOrdersAsync(
        DateTime cutoffUtc,
        int limit,
        CancellationToken cancellationToken = default)
    {
        return await _context.SubscriptionOrders
            .Include(o => o.MonthlySubscription)
            .Where(o => o.Status == SubscriptionOrderStatus.Pending && o.HoldExpiresAt <= cutoffUtc)
            .OrderBy(o => o.HoldExpiresAt)
            .ThenBy(o => o.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MonthlySubscription>> GetExpiredActiveSubscriptionsAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        return await _context.MonthlySubscriptions
            .Where(x => x.Status == SubscriptionStatus.Active && x.EndDate <= nowUtc)
            .OrderBy(x => x.EndDate)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MonthlySubscription>> GetExpiredActiveSubscriptionsAsync(
        DateTime nowUtc,
        int limit,
        CancellationToken cancellationToken = default)
    {
        return await _context.MonthlySubscriptions
            .Where(x => x.Status == SubscriptionStatus.Active && x.EndDate <= nowUtc)
            .OrderBy(x => x.EndDate)
            .ThenBy(x => x.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task AddAsync(MonthlySubscription subscription, CancellationToken cancellationToken = default)
    {
        await _context.MonthlySubscriptions.AddAsync(subscription, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task AddOrderAsync(SubscriptionOrder order, CancellationToken cancellationToken = default)
    {
        await _context.SubscriptionOrders.AddAsync(order, cancellationToken);
    }

    /// <inheritdoc/>
    public void Update(MonthlySubscription subscription)
    {
        _context.MonthlySubscriptions.Update(subscription);
    }

    /// <inheritdoc/>
    public void UpdateOrder(SubscriptionOrder order)
    {
        _context.SubscriptionOrders.Update(order);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<LotSubscriptionReferenceMetadata>> GetLotOrderReferenceMetadataAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        var subscriptions = await _context.MonthlySubscriptions
            .AsNoTracking()
            .Where(s => s.ParkingLotId == parkingLotId)
            .Select(s => new { s.Id, s.PlateNumber, s.VehicleType })
            .ToListAsync(cancellationToken);

        if (subscriptions.Count == 0)
            return [];

        var subIds = subscriptions.Select(s => s.Id).ToList();
        var orders = await _context.SubscriptionOrders
            .AsNoTracking()
            .Where(o => subIds.Contains(o.MonthlySubscriptionId))
            .Select(o => new
            {
                o.Id,
                o.MonthlySubscriptionId,
                o.OrderType,
            })
            .ToListAsync(cancellationToken);

        var subById = subscriptions.ToDictionary(s => s.Id);
        var items = new Dictionary<Guid, LotSubscriptionReferenceMetadata>();

        foreach (var sub in subscriptions)
        {
            items[sub.Id] = new LotSubscriptionReferenceMetadata(sub.Id, sub.PlateNumber, sub.VehicleType, null);
        }

        foreach (var order in orders)
        {
            if (subById.TryGetValue(order.MonthlySubscriptionId, out var parent))
            {
                items[order.Id] = new LotSubscriptionReferenceMetadata(order.Id, parent.PlateNumber, parent.VehicleType, order.OrderType);
            }
        }

        return items.Values.ToList();
    }
}
