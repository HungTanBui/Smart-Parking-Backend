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
/// <param name="SendPush">Also dispatch an external Web Push / FCM notification.</param>
/// <param name="Priority">Notification priority (<c>Normal</c> or <c>High</c>).</param>
public sealed record NotificationMessage(
    Guid UserId,
    string Category,
    string Title,
    string Body,
    string? LinkUrl,
    string? ReferenceId,
    string DedupKey,
    bool SendEmail,
    bool SendPush = false,
    string Priority = "Normal");

/// <summary>
/// Best-effort notification delivery. Call it only after the change is committed; it never throws.
/// </summary>
public interface INotificationSender
{
    /// <summary>Sends the notification; failures are logged and swallowed.</summary>
    /// <param name="message">The notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SendAsync(NotificationMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Sends the notification and returns whether the downstream Notification Service accepted it.
    /// Defaults to calling <see cref="SendAsync"/> and returning <c>true</c> for backward-compatible test doubles.
    /// </summary>
    /// <param name="message">The notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if delivery succeeded; <c>false</c> if Notification Service failed or timed out.</returns>
    async Task<bool> TrySendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        await SendAsync(message, cancellationToken);
        return true;
    }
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
        null, s.Id.ToString(), $"session:{s.Id}:checkin", true, SendPush: true);

    /// <summary>Vehicle left; null when the vehicle has no registered owner.</summary>
    /// <param name="s">The session.</param>
    /// <returns>The notification or null.</returns>
    public static NotificationMessage? CheckedOut(ParkingSession s) => s.OwnerUserId is not { } owner ? null : new(
        owner, "Session", "Xe của bạn đã ra khỏi bãi",
        $"Xe đã ra lúc {Bold(Local(s.ExitTimeUtc ?? DateTime.UtcNow))} từ ô {Bold(s.SlotCode)}. Phí gửi xe: {Bold(string.Create(Vi, $"{s.TotalFeeVnd:N0} đ"))}.",
        null, s.Id.ToString(), $"session:{s.Id}:checkout", true, SendPush: true);

    /// <summary>
    /// High-priority security alert sent when check-out occurs with a plate mismatch and/or lost ticket;
    /// null when the vehicle has no registered owner or neither anomaly occurred.
    /// </summary>
    /// <param name="s">The completed parking session.</param>
    /// <param name="plateMismatch">Whether the exit plate differed from the entry plate.</param>
    /// <param name="lostTicket">Whether check-out proceeded under the lost-ticket flow.</param>
    /// <returns>The high-priority security alert notification, or null.</returns>
    public static NotificationMessage? CheckoutSecurityAlert(ParkingSession s, bool plateMismatch, bool lostTicket)
    {
        if (s.OwnerUserId is not { } owner || (!plateMismatch && !lostTicket))
        {
            return null;
        }

        var detail = (plateMismatch, lostTicket) switch
        {
            (true, true) => "biển số ra không khớp biển số lúc vào và xác nhận mất vé",
            (true, false) => "biển số ra không khớp biển số lúc vào",
            _ => "xác nhận mất vé khi ra bãi"
        };

        return new NotificationMessage(
            UserId: owner,
            Category: "Session",
            Title: "Cảnh báo an ninh khi xe ra bãi",
            Body: $"Phiên {Bold(s.SessionCode)} tại ô {Bold(s.SlotCode)} đã ra bãi lúc {Bold(Local(s.ExitTimeUtc ?? DateTime.UtcNow))} với cảnh báo {Bold(detail)}. Nếu không phải bạn thực hiện, vui lòng liên hệ quản lý bãi xe ngay.",
            LinkUrl: null,
            ReferenceId: s.Id.ToString(),
            DedupKey: $"session:{s.Id}:security-alert",
            SendEmail: true,
            SendPush: true,
            Priority: "High");
    }

    /// <summary>
    /// Pre-expiry warning sent before a booked parking stay reaches its scheduled end time;
    /// null when the session has no registered owner.
    /// Includes vehicle plate, parking lot name, local (UTC+7) expected end time, and checkout/fee guidance.
    /// </summary>
    /// <param name="s">The active parking session.</param>
    /// <param name="endTimeUtc">Scheduled end time (UTC) of the reservation.</param>
    /// <param name="lotName">Optional parking lot display name resolved from Parking Service.</param>
    /// <param name="warningMinutes">Lead time threshold in minutes (defaults to 15).</param>
    /// <returns>The multi-channel notification, or null.</returns>
    public static NotificationMessage? ExpiringSoon(
        ParkingSession s,
        DateTime endTimeUtc,
        string? lotName = null,
        int warningMinutes = 15)
    {
        if (s.OwnerUserId is not { } owner)
        {
            return null;
        }

        var normalizedEndUtc = DateTime.SpecifyKind(endTimeUtc, DateTimeKind.Utc);
        var resolvedLot = string.IsNullOrWhiteSpace(lotName) ? "bãi đỗ xe SPACEIN" : lotName.Trim();
        var expiryLocal = normalizedEndUtc.AddHours(7).ToString("HH:mm dd/MM/yyyy", Vi);
        var effectiveMinutes = warningMinutes > 0 ? warningMinutes : 15;

        return new NotificationMessage(
            UserId: owner,
            Category: "Session",
            Title: "Phiên đỗ xe sắp hết hạn",
            Body: $"Xe {Bold(s.EntryLicensePlate)} (phiên {Bold(s.SessionCode)}) tại {Bold(resolvedLot)} - ô {Bold(s.SlotCode)} sắp hết giờ dự kiến lúc {Bold(expiryLocal)}. Vui lòng đưa xe ra bãi đúng giờ hoặc đảm bảo ví SpaceIn Pay đủ số dư để thanh toán phí phát sinh (nếu có) khi checkout.",
            LinkUrl: "/vehicles",
            ReferenceId: s.Id.ToString(),
            DedupKey: $"session:{s.Id}:expiring:{effectiveMinutes}m:{normalizedEndUtc:yyyyMMddHHmmss}",
            SendEmail: true,
            SendPush: true,
            Priority: "Normal");
    }

    /// <summary>
    /// Escalating overstay alert sent when a booked parking stay exceeds its scheduled end time;
    /// null when the session has no registered owner.
    /// </summary>
    /// <param name="s">The active parking session.</param>
    /// <param name="endTimeUtc">Scheduled end time (UTC) of the reservation.</param>
    /// <param name="overstayMinutes">Elapsed minutes past <paramref name="endTimeUtc"/>.</param>
    /// <param name="stage">Escalation stage (1, 2, or 3).</param>
    /// <returns>The overstay notification, or null.</returns>
    public static NotificationMessage? OverstayAlert(ParkingSession s, DateTime endTimeUtc, int overstayMinutes, int stage) =>
        s.OwnerUserId is not { } owner ? null : new(
            UserId: owner,
            Category: "Session",
            Title: "Cảnh báo quá hạn đỗ xe",
            Body: $"Phiên {Bold(s.SessionCode)} tại ô {Bold(s.SlotCode)} đã quá giờ đặt chỗ ({Bold(Local(endTimeUtc))}) khoảng {Bold($"{Math.Max(1, overstayMinutes)} phút")}. Phí phát sinh được tính theo thời gian đỗ thực tế.",
            LinkUrl: null,
            ReferenceId: s.Id.ToString(),
            DedupKey: $"session:{s.Id}:overstay-{stage}",
            SendEmail: stage >= 2,
            SendPush: true,
            Priority: stage >= 3 ? "High" : "Normal");

    /// <summary>
    /// High-priority alert sent when a non-reservation session stays parked past the long-stay threshold;
    /// null when the session has no registered owner.
    /// </summary>
    /// <param name="s">The active parking session.</param>
    /// <param name="parkedHours">Elapsed hours since check-in.</param>
    /// <returns>The long-stay notification, or null.</returns>
    public static NotificationMessage? LongStayAlert(ParkingSession s, int parkedHours) =>
        s.OwnerUserId is not { } owner ? null : new(
            UserId: owner,
            Category: "Session",
            Title: "Cảnh báo xe đỗ quá lâu",
            Body: $"Phiên {Bold(s.SessionCode)} tại ô {Bold(s.SlotCode)} đã đỗ liên tục {Bold($"{Math.Max(1, parkedHours)} giờ")} kể từ {Bold(Local(s.EntryTimeUtc))}. Vui lòng kiểm tra tình trạng gửi xe.",
            LinkUrl: null,
            ReferenceId: s.Id.ToString(),
            DedupKey: $"session:{s.Id}:longstay-24h",
            SendEmail: true,
            SendPush: true,
            Priority: "High");

    /// <summary>
    /// High-priority notification sent when a wrong-slot vehicle is relocated by staff to a penalty-zone slot;
    /// null when the session has no registered owner. Never includes the full license plate.
    /// </summary>
    /// <param name="s">The relocated parking session.</param>
    /// <param name="originalSlotCode">The original slot code assigned to the session.</param>
    /// <param name="misplacedSlotCode">The slot code where the vehicle was wrongly parked.</param>
    /// <param name="targetPenaltySlotCode">The penalty-zone slot code where the vehicle was moved.</param>
    /// <param name="violationId">The violation record identifier used for deduplication.</param>
    /// <returns>The relocation notification, or null.</returns>
    public static NotificationMessage? VehicleRelocatedToPenaltySlot(
        ParkingSession s,
        string originalSlotCode,
        string misplacedSlotCode,
        string targetPenaltySlotCode,
        Guid violationId) =>
        s.OwnerUserId is not { } owner ? null : new(
            UserId: owner,
            Category: "Session",
            Title: "Xe của bạn đã được di dời sang khu vực phạt",
            Body: $"Phiên {Bold(s.SessionCode)} (ô chỉ định {Bold(originalSlotCode)}) đỗ sai tại ô {Bold(misplacedSlotCode)} đã được nhân viên di dời sang khu vực phạt tại ô {Bold(targetPenaltySlotCode)}.",
            LinkUrl: null,
            ReferenceId: s.Id.ToString(),
            DedupKey: $"session:{s.Id}:relocated:{violationId}",
            SendEmail: true,
            SendPush: true,
            Priority: "High");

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
