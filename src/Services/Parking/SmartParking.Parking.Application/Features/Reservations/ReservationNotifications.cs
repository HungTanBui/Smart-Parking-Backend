using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Application.Features.Reservations;

/// <summary>
/// Notification texts for reservation changes. No plate number: the body may end up in an email.
/// </summary>
public static class ReservationNotifications
{
    private const string Category = "Booking";
    private const string Link = "/history";

    /// <summary>Booking held, waiting for payment.</summary>
    /// <param name="r">The reservation.</param>
    /// <returns>The notification.</returns>
    public static NotificationMessage Created(Reservation r) => Build(r, "created", "Đã giữ chỗ, chờ thanh toán",
        $"Ô {r.SlotCode} được giữ đến {Local(r.HoldExpiresAt)}. Thanh toán trước giờ này để xác nhận đặt chỗ {r.ReservationCode}.",
        sendEmail: false);

    /// <summary>Booking paid and confirmed.</summary>
    /// <param name="r">The reservation.</param>
    /// <returns>The notification.</returns>
    public static NotificationMessage Confirmed(Reservation r) => Build(r, "confirmed", "Đặt chỗ đã được xác nhận",
        $"Đặt chỗ {r.ReservationCode} ở ô {r.SlotCode} từ {Local(r.StartTime)} đến {Local(r.EndTime)} đã thanh toán {r.TotalAmount:N0} đ.",
        sendEmail: true);

    /// <summary>Booking cancelled.</summary>
    /// <param name="r">The reservation.</param>
    /// <returns>The notification.</returns>
    public static NotificationMessage Cancelled(Reservation r) => Build(r, "cancelled", "Đặt chỗ đã bị huỷ",
        $"Đặt chỗ {r.ReservationCode} ở ô {r.SlotCode} đã được huỷ.",
        sendEmail: true);

    /// <summary>Hold ran out before payment.</summary>
    /// <param name="r">The reservation.</param>
    /// <returns>The notification.</returns>
    public static NotificationMessage Expired(Reservation r) => Build(r, "expired", "Giữ chỗ đã hết hạn",
        $"Đặt chỗ {r.ReservationCode} ở ô {r.SlotCode} đã hết thời gian giữ vì chưa thanh toán.",
        sendEmail: true);

    /// <summary>
    /// Builds the message with a per-reservation dedup key.
    /// </summary>
    /// <param name="r">The reservation.</param>
    /// <param name="eventName">Event suffix of the dedup key.</param>
    /// <param name="title">Title.</param>
    /// <param name="body">Body.</param>
    /// <param name="sendEmail">Also email it.</param>
    /// <returns>The notification.</returns>
    private static NotificationMessage Build(Reservation r, string eventName, string title, string body, bool sendEmail) =>
        new(r.UserId, Category, title, body, Link, r.Id.ToString(), $"reservation:{r.Id}:{eventName}", sendEmail);

    /// <summary>
    /// Formats a UTC time in Vietnam time (UTC+7, no daylight saving).
    /// </summary>
    /// <param name="utc">UTC time.</param>
    /// <returns>"HH:mm dd/MM".</returns>
    private static string Local(DateTime utc) => utc.AddHours(7).ToString("HH:mm dd/MM");
}
