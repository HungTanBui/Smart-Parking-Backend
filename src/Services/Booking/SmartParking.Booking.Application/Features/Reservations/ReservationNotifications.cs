using System.Globalization;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;

namespace SmartParking.Booking.Application.Features.Reservations;

/// <summary>
/// Helper for constructing user-facing notification messages for reservation lifecycle events.
/// </summary>
public static class ReservationNotifications
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private const string Category = "Booking";
    private const string PayLink = "/booking?tab=history";
    private const string ViewLink = "/history";

    /// <summary>
    /// Builds notification message for a newly created pending reservation.
    /// </summary>
    /// <param name="r">The reservation entity.</param>
    /// <returns>A configured notification message.</returns>
    public static NotificationMessage Created(Reservation r) => Build(
        r,
        "created",
        "Đã giữ chỗ, chờ thanh toán",
        $"Ô {Bold(r.SlotCode)} được giữ {Bold($"{Math.Round((r.HoldExpiresAt - r.CreatedAt).TotalMinutes):0} phút")}, đến {Bold(Local(r.HoldExpiresAt))}. Thanh toán trước giờ này để xác nhận đặt chỗ {Bold(r.ReservationCode)}.",
        PayLink,
        sendEmail: false);

    /// <summary>
    /// Builds notification message for a confirmed reservation.
    /// </summary>
    /// <param name="r">The reservation entity.</param>
    /// <returns>A configured notification message.</returns>
    public static NotificationMessage Confirmed(Reservation r) => Build(
        r,
        "confirmed",
        "Đặt chỗ đã được xác nhận",
        $"Đặt chỗ {Bold(r.ReservationCode)} ở ô {Bold(r.SlotCode)} từ {Bold(Local(r.StartTime))} đến {Bold(Local(r.EndTime))} đã thanh toán {Bold(string.Create(Vi, $"{r.TotalAmount:N0} đ"))}.",
        ViewLink,
        sendEmail: true);

    /// <summary>
    /// Builds notification message for a cancelled reservation.
    /// </summary>
    /// <param name="r">The reservation entity.</param>
    /// <returns>A configured notification message.</returns>
    public static NotificationMessage Cancelled(Reservation r) => Build(
        r,
        "cancelled",
        "Đặt chỗ đã bị huỷ",
        $"Đặt chỗ {Bold(r.ReservationCode)} ở ô {Bold(r.SlotCode)} đã được huỷ.",
        link: null,
        sendEmail: false);

    /// <summary>
    /// Builds notification message for a cancelled monthly subscription.
    /// </summary>
    /// <param name="s">The monthly subscription entity.</param>
    /// <returns>A configured notification message.</returns>
    public static NotificationMessage SubscriptionCancelled(MonthlySubscription s) =>
        new(
            s.UserId,
            Category,
            "Vé tháng đã bị huỷ",
            $"Vé tháng {Bold(s.SubscriptionCode)} ({Bold(s.PlateNumber)}) đã được huỷ.",
            "/subscriptions",
            s.Id.ToString(),
            $"subscription:{s.Id}:cancelled",
            SendEmail: false);

    /// <summary>
    /// Builds an expiry-reminder notification for an active monthly subscription before its end date.
    /// Includes lot name, plate number, local (UTC+7) expiration date, and renewal instructions.
    /// </summary>
    /// <param name="s">The active monthly subscription entity.</param>
    /// <param name="daysBefore">Configured reminder lead time in days.</param>
    /// <returns>A configured notification message.</returns>
    public static NotificationMessage SubscriptionExpiringSoon(MonthlySubscription s, int daysBefore)
    {
        var lotName = string.IsNullOrWhiteSpace(s.ParkingLotName) ? "bãi đỗ xe SPACEIN" : s.ParkingLotName.Trim();
        var expiryLocal = s.EndDate.ToUniversalTime().AddHours(7).ToString("HH:mm dd/MM/yyyy", Vi);
        return new NotificationMessage(
            UserId: s.UserId,
            Category: Category,
            Title: "Vé tháng sắp hết hạn",
            Body: $"Vé tháng {Bold(s.SubscriptionCode)} cho xe {Bold(s.PlateNumber)} tại {Bold(lotName)} sẽ hết hạn vào {Bold(expiryLocal)}. Vui lòng vào mục Vé tháng của tôi và chọn \"Gia hạn vé tháng\" để tiếp tục sử dụng không gián đoạn.",
            LinkUrl: $"/subscriptions?subscriptionId={s.Id}",
            ReferenceId: s.Id.ToString(),
            DedupKey: $"subscription:{s.Id}:expiring:{daysBefore}d:{s.EndDate.ToUniversalTime():yyyyMMddHHmmss}",
            SendEmail: true,
            SendPush: true,
            Priority: "Normal");
    }

    /// <summary>
    /// Builds notification message for an expired reservation.
    /// </summary>
    /// <param name="r">The reservation entity.</param>
    /// <returns>A configured notification message.</returns>
    public static NotificationMessage Expired(Reservation r) => Build(
        r,
        "expired",
        "Giữ chỗ đã hết hạn",
        $"Đặt chỗ {Bold(r.ReservationCode)} ở ô {Bold(r.SlotCode)} đã hết thời gian giữ vì chưa thanh toán.",
        link: null,
        sendEmail: false);

    /// <summary>The booked slot was still taken at hold time, so the booking moved to another slot.</summary>
    public static NotificationMessage SlotChanged(Reservation r, string previousSlotCode) => Build(
        r,
        $"slot-changed:{r.SlotCode}",
        "Ô đỗ của bạn đã được đổi",
        $"Ô {Bold(previousSlotCode)} chưa trống nên đặt chỗ {Bold(r.ReservationCode)} được chuyển sang ô {Bold(r.SlotCode)} cùng bãi, giữ nguyên giờ và giá.",
        ViewLink,
        sendEmail: true);

    /// <summary>No slot of the lot is free at hold time; staff resolve it at the gate.</summary>
    public static NotificationMessage SlotUnavailable(Reservation r) => Build(
        r,
        "slot-unavailable",
        "Ô đặt trước chưa sẵn sàng",
        $"Ô {Bold(r.SlotCode)} của đặt chỗ {Bold(r.ReservationCode)} đang có xe và bãi chưa có ô khác trống. Khi đến, vui lòng báo nhân viên tại cổng để được xếp chỗ; bạn có thể huỷ trước giờ bắt đầu hơn 1 giờ để được hoàn 100%.",
        ViewLink,
        sendEmail: true);

    private static NotificationMessage Build(Reservation r, string eventName, string title, string body, string? link, bool sendEmail) =>
        new(r.UserId, Category, title, body, link, r.Id.ToString(), $"reservation:{r.Id}:{eventName}", sendEmail);

    private static string Local(DateTime utc) => utc.AddHours(7).ToString("HH:mm dd/MM", Vi);

    private static string Bold(string value) => $"**{value.Replace("*", string.Empty)}**";
}
