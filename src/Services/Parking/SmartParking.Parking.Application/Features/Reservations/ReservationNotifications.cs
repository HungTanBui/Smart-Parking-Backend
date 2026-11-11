using System.Globalization;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Application.Features.Reservations;

/// <summary>
/// Notification texts for reservation changes. No plate number: the body may end up in an email.
/// Key facts are wrapped in **…** so the app and the email can highlight them.
/// </summary>
public static class ReservationNotifications
{
    // Containers run with an invariant/English culture; pin vi-VN so money reads "1.000 đ" and dates keep "/".
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    private const string Category = "Booking";

    // Links only where the user has something to do: pay a held booking (paid from the booking history tab) or view a confirmed one.
    private const string PayLink = "/booking?tab=history";
    private const string ViewLink = "/history";

    /// <summary>Booking held, waiting for payment.</summary>
    /// <param name="r">The reservation.</param>
    /// <returns>The notification.</returns>
    public static NotificationMessage Created(Reservation r) => Build(r, "created", "Đã giữ chỗ, chờ thanh toán",
        $"Ô {Bold(r.SlotCode)} được giữ {Bold($"{Math.Round((r.HoldExpiresAt - r.CreatedAt).TotalMinutes):0} phút")}, đến {Bold(Local(r.HoldExpiresAt))}. Thanh toán trước giờ này để xác nhận đặt chỗ {Bold(r.ReservationCode)}.",
        PayLink, sendEmail: false);

    /// <summary>Booking paid and confirmed.</summary>
    /// <param name="r">The reservation.</param>
    /// <returns>The notification.</returns>
    public static NotificationMessage Confirmed(Reservation r) => Build(r, "confirmed", "Đặt chỗ đã được xác nhận",
        $"Đặt chỗ {Bold(r.ReservationCode)} ở ô {Bold(r.SlotCode)} từ {Bold(Local(r.StartTime))} đến {Bold(Local(r.EndTime))} đã thanh toán {Bold(string.Create(Vi, $"{r.TotalAmount:N0} đ"))}.",
        ViewLink, sendEmail: true);

    /// <summary>Booking cancelled.</summary>
    /// <param name="r">The reservation.</param>
    /// <returns>The notification.</returns>
    public static NotificationMessage Cancelled(Reservation r) => Build(r, "cancelled", "Đặt chỗ đã bị huỷ",
        $"Đặt chỗ {Bold(r.ReservationCode)} ở ô {Bold(r.SlotCode)} đã được huỷ.",
        link: null, sendEmail: false);

    /// <summary>Hold ran out before payment.</summary>
    /// <param name="r">The reservation.</param>
    /// <returns>The notification.</returns>
    public static NotificationMessage Expired(Reservation r) => Build(r, "expired", "Giữ chỗ đã hết hạn",
        $"Đặt chỗ {Bold(r.ReservationCode)} ở ô {Bold(r.SlotCode)} đã hết thời gian giữ vì chưa thanh toán.",
        link: null, sendEmail: false);

    /// <summary>
    /// Builds the message with a per-reservation dedup key.
    /// </summary>
    /// <param name="r">The reservation.</param>
    /// <param name="eventName">Event suffix of the dedup key.</param>
    /// <param name="title">Title.</param>
    /// <param name="body">Body.</param>
    /// <param name="link">App path when the user needs to act; null for purely informational ones.</param>
    /// <param name="sendEmail">Also email it.</param>
    /// <returns>The notification.</returns>
    private static NotificationMessage Build(Reservation r, string eventName, string title, string body, string? link, bool sendEmail) =>
        new(r.UserId, Category, title, body, link, r.Id.ToString(), $"reservation:{r.Id}:{eventName}", sendEmail);

    /// <summary>
    /// Formats a UTC time in Vietnam time (UTC+7, no daylight saving).
    /// </summary>
    /// <param name="utc">UTC time.</param>
    /// <returns>"HH:mm dd/MM".</returns>
    private static string Local(DateTime utc) => utc.AddHours(7).ToString("HH:mm dd/MM", Vi);

    /// <summary>
    /// Marks a fact for highlighting. Stars are removed from the value (slot codes are typed by managers) so data cannot add or break markers.
    /// </summary>
    /// <param name="value">The fact.</param>
    /// <returns>"**value**".</returns>
    public static string Bold(string value) => $"**{value.Replace("*", string.Empty)}**";
}
