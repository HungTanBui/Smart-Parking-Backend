using System.Globalization;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Common.Interfaces;

/// <summary>A notification for one user, sent to Notification Service.</summary>
/// <param name="UserId">Recipient.</param>
/// <param name="Category">Booking, Payment or Session.</param>
/// <param name="Title">Short title.</param>
/// <param name="Body">Body text; never a full plate or email.</param>
/// <param name="LinkUrl">Relative app path, or null.</param>
/// <param name="ReferenceId">Id of the source record.</param>
/// <param name="DedupKey">Same key for the same user is delivered once, so retries are safe.</param>
/// <param name="SendEmail">Also email it (if the user keeps email on).</param>
public sealed record NotificationMessage(
    Guid UserId, string Category, string Title, string Body, string? LinkUrl, string? ReferenceId, string DedupKey, bool SendEmail);

/// <summary>
/// Best-effort notification delivery. Call it only after the change is committed; it never throws.
/// </summary>
public interface INotificationSender
{
    /// <summary>Sends the notification; failures are logged and swallowed.</summary>
    /// <param name="message">The notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SendAsync(NotificationMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Check-in/check-out notification texts (US-7.2). No plate number: the body may end up in an email.
/// Key facts are wrapped in **…** so the app and the email can highlight them.
/// No link: check-in/out is informational, the user has nothing to do.
/// </summary>
public static class SessionNotifications
{
    // Containers run with an invariant/English culture; pin vi-VN so money reads "1.000 đ" and dates keep "/".
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Vehicle entered; null when the vehicle has no registered owner.</summary>
    /// <param name="s">The session.</param>
    /// <returns>The notification or null.</returns>
    public static NotificationMessage? CheckedIn(ParkingSession s) => s.OwnerUserId is not { } owner ? null : new(
        owner, "Session", "Xe của bạn đã vào bãi",
        $"Xe đã vào bãi lúc {Bold(Local(s.EntryTimeUtc))}, đỗ tại ô {Bold(s.SlotCode)}.",
        null, s.Id.ToString(), $"session:{s.Id}:checkin", true);

    /// <summary>Vehicle left; null when the vehicle has no registered owner.</summary>
    /// <param name="s">The session.</param>
    /// <returns>The notification or null.</returns>
    public static NotificationMessage? CheckedOut(ParkingSession s) => s.OwnerUserId is not { } owner ? null : new(
        owner, "Session", "Xe của bạn đã ra khỏi bãi",
        $"Xe đã ra lúc {Bold(Local(s.ExitTimeUtc ?? DateTime.UtcNow))} từ ô {Bold(s.SlotCode)}. Phí gửi xe: {Bold(string.Create(Vi, $"{s.TotalFeeVnd:N0} đ"))}.",
        null, s.Id.ToString(), $"session:{s.Id}:checkout", true);

    /// <summary>
    /// Staff screen notification when the entry barrier auto-opens (US-5.2).
    /// </summary>
    /// <param name="staffUserId">Authenticated staff user receiving the SignalR alert.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="normalizedPlate">Normalized license plate used only for deduplication.</param>
    /// <param name="reason">Rule that triggered the automatic barrier open.</param>
    /// <param name="reservationCode">Matched reservation code, if any.</param>
    /// <param name="timestampUtc">UTC timestamp of the scan.</param>
    /// <returns>A real-time in-app notification for the staff member.</returns>
    public static NotificationMessage BarrierOpened(
        Guid staffUserId,
        Guid parkingLotId,
        string normalizedPlate,
        BarrierTriggerReason reason,
        string? reservationCode = null,
        DateTime? timestampUtc = null)
    {
        var utc = timestampUtc ?? DateTime.UtcNow;
        var detail = reason switch
        {
            BarrierTriggerReason.HighConfidenceAndBookingMatched =>
                $"Độ tin cậy nhận diện {Bold("> 90%")} và khớp đặt chỗ {Bold(reservationCode ?? string.Empty)}.",
            BarrierTriggerReason.BookingMatched =>
                $"Biển số khớp đặt chỗ {Bold(reservationCode ?? string.Empty)}.",
            _ =>
                $"Độ tin cậy nhận diện đạt {Bold("> 90%")}."
        };

        return new NotificationMessage(
            UserId: staffUserId,
            Category: "Session",
            Title: "Đã mở barrier",
            Body: $"Đã mở barrier tự động lúc {Bold(Local(utc))}. {detail}",
            LinkUrl: null,
            ReferenceId: parkingLotId.ToString(),
            DedupKey: $"barrier:entry:{parkingLotId}:{normalizedPlate}:{utc:yyyyMMddHHmm}",
            SendEmail: false);
    }

    /// <summary>
    /// Staff screen notification when a temporary parking session is automatically created for a guest vehicle (US-5.5).
    /// </summary>
    /// <param name="staffUserId">Authenticated staff user receiving the SignalR alert.</param>
    /// <param name="session">The newly created active parking session.</param>
    /// <returns>A real-time in-app notification for the staff member.</returns>
    public static NotificationMessage GuestSessionAutoCreated(
        Guid staffUserId,
        ParkingSession session)
    {
        return new NotificationMessage(
            UserId: staffUserId,
            Category: "Session",
            Title: "Đã tạo phiên đỗ xe vãng lai tự động",
            Body: $"Xe vãng lai {Bold(session.EntryLicensePlate)} đã vào bãi lúc {Bold(Local(session.EntryTimeUtc))}, tự động xếp vào ô {Bold(session.SlotCode)}. Mã phiên: {Bold(session.SessionCode)}.",
            LinkUrl: null,
            ReferenceId: session.Id.ToString(),
            DedupKey: $"session:{session.Id}:guest-auto-checkin",
            SendEmail: false);
    }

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
