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

    private static NotificationMessage Build(Reservation r, string eventName, string title, string body, string? link, bool sendEmail) =>
        new(r.UserId, Category, title, body, link, r.Id.ToString(), $"reservation:{r.Id}:{eventName}", sendEmail);

    private static string Local(DateTime utc) => utc.AddHours(7).ToString("HH:mm dd/MM", Vi);

    private static string Bold(string value) => $"**{value.Replace("*", string.Empty)}**";
}
