using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Application.DTOs;

/// <summary>
/// Request payload to register a new monthly parking subscription (random/flexible slot only).
/// </summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="PlanType">Slot allocation mode (defaults to and only supports "Random").</param>
/// <param name="SlotId">Unused for random-slot subscriptions; must be null.</param>
/// <param name="PlateNumber">Vehicle license plate number.</param>
/// <param name="VehicleType">Vehicle type code (e.g., car4, suv, ev).</param>
/// <param name="StartDate">Subscription start timestamp (UTC).</param>
/// <param name="Months">Duration in months (1 to 12).</param>
public sealed record CreateSubscriptionRequest(
    Guid ParkingLotId,
    string? PlanType = "Random",
    Guid? SlotId = null,
    string PlateNumber = "",
    string? VehicleType = null,
    DateTime StartDate = default,
    int Months = 1);

/// <summary>
/// Request payload to renew an existing monthly parking subscription.
/// </summary>
/// <param name="Months">Additional months to extend (1 to 12).</param>
public sealed record RenewSubscriptionRequest(int Months = 1);

/// <summary>
/// Quote response DTO for previewing a monthly subscription fee and availability.
/// </summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="PlanType">"Fixed" or "Random".</param>
/// <param name="StartDate">Proposed start time (UTC).</param>
/// <param name="EndDate">Proposed end time (UTC).</param>
/// <param name="Months">Number of months.</param>
/// <param name="MonthlyFee">Unit monthly fee in VND.</param>
/// <param name="TotalAmount">Total fee in VND.</param>
/// <param name="RemainingRandomQuota">Remaining random subscription quota for the lot (populated for Random plan).</param>
/// <param name="MaxSubscriptionQuota">Maximum monthly subscriptions allowed for the lot (&lt; 30% of usable lot capacity).</param>
/// <param name="LotCapacity">Usable slot capacity of the lot used for quota calculation.</param>
public sealed record SubscriptionQuoteDto(
    Guid ParkingLotId,
    string PlanType,
    DateTime StartDate,
    DateTime EndDate,
    int Months,
    long MonthlyFee,
    long TotalAmount,
    int? RemainingRandomQuota = null,
    int? MaxSubscriptionQuota = null,
    int? LotCapacity = null);

/// <summary>
/// DTO representing a payable order for subscription registration or renewal.
/// </summary>
public sealed record SubscriptionOrderDto(
    Guid Id,
    string OrderCode,
    Guid MonthlySubscriptionId,
    string OrderType,
    int Months,
    long UnitMonthlyFee,
    long Amount,
    DateTime NewEndDate,
    string Status,
    DateTime HoldExpiresAt,
    int RemainingHoldSeconds,
    DateTime? PaidAt = null)
{
    /// <summary>
    /// Maps a <see cref="SubscriptionOrder"/> entity to <see cref="SubscriptionOrderDto"/>.
    /// </summary>
    /// <param name="order">The subscription order entity.</param>
    /// <param name="nowUtc">Reference UTC timestamp.</param>
    /// <returns>A mapped <see cref="SubscriptionOrderDto"/>.</returns>
    public static SubscriptionOrderDto FromEntity(SubscriptionOrder order, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var remainingSeconds = order.Status == SubscriptionOrderStatus.Pending && order.HoldExpiresAt > now
            ? (int)Math.Min(900, Math.Max(0, Math.Ceiling((order.HoldExpiresAt - now).TotalSeconds)))
            : 0;

        return new SubscriptionOrderDto(
            order.Id,
            order.OrderCode,
            order.MonthlySubscriptionId,
            order.OrderType.ToString(),
            order.Months,
            order.UnitMonthlyFee,
            order.Amount,
            order.NewEndDate,
            order.Status.ToString(),
            order.HoldExpiresAt,
            remainingSeconds,
            order.PaidAt);
    }
}

/// <summary>
/// DTO representing a monthly parking subscription.
/// </summary>
public sealed record SubscriptionDto(
    Guid Id,
    string SubscriptionCode,
    Guid ParkingLotId,
    string? ParkingLotName,
    string PlanType,
    Guid? SlotId,
    string? SlotCode,
    string PlateNumber,
    string VehicleType,
    DateTime StartDate,
    DateTime EndDate,
    int TotalMonths,
    long MonthlyFee,
    long TotalAmount,
    string Status,
    DateTime HoldExpiresAt,
    int RemainingHoldSeconds,
    DateTime? ActivatedAt = null,
    DateTime? CancelledAt = null,
    Guid? PendingOrderId = null,
    IReadOnlyList<SubscriptionOrderDto>? Orders = null,
    int? CancellationRefundPercent = null,
    long? RefundAmount = null,
    string? RefundChannel = null)
{
    /// <summary>
    /// Maps a <see cref="MonthlySubscription"/> entity to <see cref="SubscriptionDto"/>.
    /// </summary>
    /// <param name="entity">The monthly subscription entity.</param>
    /// <param name="nowUtc">Reference UTC timestamp.</param>
    /// <returns>A mapped <see cref="SubscriptionDto"/>.</returns>
    public static SubscriptionDto FromEntity(MonthlySubscription entity, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var pendingOrder = entity.Orders
            .Where(o => o.Status == SubscriptionOrderStatus.Pending && o.HoldExpiresAt > now)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefault();

        var remainingSeconds = pendingOrder != null
            ? (int)Math.Min(900, Math.Max(0, Math.Ceiling((pendingOrder.HoldExpiresAt - now).TotalSeconds)))
            : (entity.Status == SubscriptionStatus.Pending && entity.HoldExpiresAt > now
                ? (int)Math.Min(900, Math.Max(0, Math.Ceiling((entity.HoldExpiresAt - now).TotalSeconds)))
                : 0);

        var orderDtos = entity.Orders
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => SubscriptionOrderDto.FromEntity(o, now))
            .ToList();

        return new SubscriptionDto(
            entity.Id,
            entity.SubscriptionCode,
            entity.ParkingLotId,
            entity.ParkingLotName,
            entity.PlanType.ToString(),
            entity.SlotId,
            entity.SlotCode,
            entity.PlateNumber,
            entity.VehicleType,
            entity.StartDate,
            entity.EndDate,
            entity.TotalMonths,
            entity.MonthlyFee,
            entity.TotalAmount,
            entity.Status.ToString(),
            entity.HoldExpiresAt,
            remainingSeconds,
            entity.ActivatedAt,
            entity.CancelledAt,
            pendingOrder?.Id,
            orderDtos,
            entity.CancellationRefundPercent);
    }
}
