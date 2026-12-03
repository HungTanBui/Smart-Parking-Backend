using System.Text.Json.Serialization;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Shared.Pricing;

namespace SmartParking.Session.Application.DTOs;

/// <summary>
/// Ticket type labels derived on the server from a session's reservation link.
/// </summary>
public static class SessionTicketTypes
{
    /// <summary>
    /// Label for a session linked to a standard hourly reservation.
    /// </summary>
    public const string Reserved = "Đặt trước";

    /// <summary>
    /// Label for a session linked to a monthly subscription booking.
    /// </summary>
    public const string Monthly = "Vé tháng";

    /// <summary>
    /// Resolves the ticket type for a reservation link and optional booking type;
    /// walk-in sessions return null so clients keep their default label.
    /// </summary>
    /// <param name="reservationId">The linked reservation identifier, if any.</param>
    /// <param name="bookingType">Optional booking type returned by Booking Service ("Hourly" or "Monthly").</param>
    /// <returns>The resolved ticket label, or null for walk-in sessions.</returns>
    public static string? From(Guid? reservationId, string? bookingType = null)
    {
        if (!reservationId.HasValue || reservationId.Value == Guid.Empty)
        {
            return null;
        }

        return string.Equals(bookingType?.Trim(), "Monthly", StringComparison.OrdinalIgnoreCase)
            ? Monthly
            : Reserved;
    }
}

/// <summary>
/// Data transfer object representing the vehicle plate recognition result.
/// </summary>
// FullImageUrl was dropped: it echoed back the base64 of the image the client just uploaded.
// Check-in has no entry plate / check-out data, so those fields are null and omitted.
public sealed record RecognitionResponseDto(
    Guid? SessionId,
    string LicensePlate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EntryLicensePlate,
    double Confidence,
    string CroppedPlateUrl,
    string? EntryFullImageUrl,
    string? EntryCroppedPlateUrl,
    string CheckInDate,
    string CheckInTime,
    string AssignedSlot,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckOutDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckOutTime,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TotalDuration,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? EstimatedFee,
    string Status,
    string? ErrorMessage = null,
    string? BodyType = null,
    bool AutoAccepted = false,
    DateTime? CheckInTimeUtc = null,
    DateTime? CheckOutTimeUtc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? BarrierOpened = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BarrierMessage = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BarrierTrigger = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReservationId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TicketType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ActiveLotName = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? IsParkedInOtherLot = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EntryBookingDto? Booking = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BookingMessage = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? FeePendingReconciliation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BookingWarningCode = null,
    // Exit mode only: surcharge and lines of the whole stay's time fee, before any prepaid booking or pass is deducted
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PeakSurchargeVnd = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PeakLineDto>? PeakLines = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? AutoPayEligible = null);

/// <summary>
/// The booking or monthly pass a vehicle enters with (US-5.1), shown to the gate staff.
/// </summary>
/// <param name="ReservationCode">Code shown to the customer.</param>
/// <param name="BookingType">"Hourly" or "Monthly".</param>
/// <param name="ReservedSlot">Booked slot code; the suggested slot of the check-in.</param>
/// <param name="ValidUntilUtc">End of the booking or pass (UTC).</param>
public sealed record EntryBookingDto(string ReservationCode, string BookingType, string? ReservedSlot, DateTime? ValidUntilUtc)
{
    /// <summary>
    /// Maps the booking found for the plate.
    /// </summary>
    /// <param name="booking">The booking.</param>
    /// <returns>The DTO.</returns>
    public static EntryBookingDto From(PrepaidBookingInfo booking) =>
        new(booking.ReservationCode, booking.IsMonthly ? "Monthly" : "Hourly", booking.SlotCode, booking.EndTimeUtc);
}

/// <summary>
/// Data transfer object representing a parking session.
/// </summary>
public sealed record ParkingSessionDto(
    Guid Id,
    string SessionCode,
    Guid ParkingLotId,
    Guid SlotId,
    string SlotCode,
    string Status,
    string EntryLicensePlate,
    string EntryDate,
    string EntryTime,
    string? EntryFullImageUrl,
    string? EntryCroppedPlateUrl,
    double EntryConfidence,
    // Exit data only exists after check-out; omit instead of sending seven nulls on check-in/lookup.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExitLicensePlate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExitDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExitTime,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExitFullImageUrl,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExitCroppedPlateUrl,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? ExitConfidence,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? IsPlateMatched,
    string TotalDuration,
    long TotalFeeVnd,
    DateTime? EntryTimeUtc = null,
    DateTime? ExitTimeUtc = null,
    // Staff screens show the booking behind a prepaid stay; omitted for walk-ins.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReservationId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TicketType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? FeePendingReconciliation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? SlotReleased = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? BookingCompleted = null,
    // Peak surcharge recorded at exit and its lines (completed sessions only)
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PeakSurchargeVnd = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PeakLineDto>? PeakLines = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckoutPaymentStatus = null)
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>
    /// Formats a UTC DateTime into Vietnam local date (dd-MM-yyyy) and time (HH:mm:ss) strings.
    /// </summary>
    /// <param name="utcTime">The UTC DateTime to format.</param>
    /// <returns>A tuple of (DateStr, TimeStr).</returns>
    public static (string DateStr, string TimeStr) FormatVietnamDateTime(DateTime utcTime)
    {
        var vnTime = DateTime.SpecifyKind(utcTime, DateTimeKind.Utc).Add(VietnamOffset);
        return (vnTime.ToString("dd-MM-yyyy"), vnTime.ToString("HH:mm:ss"));
    }

    /// <summary>
    /// Creates a <see cref="ParkingSessionDto"/> from a <see cref="ParkingSession"/> entity.
    /// </summary>
    /// <param name="session">The parking session entity.</param>
    /// <returns>A populated <see cref="ParkingSessionDto"/> instance.</returns>
    public static ParkingSessionDto From(ParkingSession session)
    {
        var (entryDate, entryTime) = FormatVietnamDateTime(session.EntryTimeUtc);
        string? exitDate = null;
        string? exitTime = null;
        if (session.ExitTimeUtc.HasValue)
        {
            (exitDate, exitTime) = FormatVietnamDateTime(session.ExitTimeUtc.Value);
        }

        return new ParkingSessionDto(
            Id: session.Id,
            SessionCode: session.SessionCode,
            ParkingLotId: session.ParkingLotId,
            SlotId: session.SlotId,
            SlotCode: session.SlotCode,
            Status: session.Status.ToString(),
            EntryLicensePlate: session.EntryLicensePlate,
            EntryDate: entryDate,
            EntryTime: entryTime,
            EntryFullImageUrl: !string.IsNullOrWhiteSpace(session.EntryFullImagePath)
                ? $"/api/v1/sessions/{session.Id}/images/entry-full"
                : null,
            EntryCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.EntryCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/entry-plate"
                : null,
            EntryConfidence: session.EntryConfidence,
            ExitLicensePlate: session.ExitLicensePlate,
            ExitDate: exitDate,
            ExitTime: exitTime,
            ExitFullImageUrl: !string.IsNullOrWhiteSpace(session.ExitFullImagePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-full"
                : null,
            ExitCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.ExitCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-plate"
                : null,
            ExitConfidence: session.ExitConfidence,
            IsPlateMatched: session.IsPlateMatched,
            TotalDuration: DurationText(session),
            TotalFeeVnd: session.TotalFeeVnd,
            EntryTimeUtc: session.EntryTimeUtc,
            ExitTimeUtc: session.ExitTimeUtc,
            ReservationId: session.ReservationId,
            TicketType: SessionTicketTypes.From(session.ReservationId),
            FeePendingReconciliation: session.FeePendingReconciliation ? true : null,
            SlotReleased: session.Status == Domain.Enums.ParkingSessionStatus.Completed ? session.SlotReleased : null,
            BookingCompleted: session.Status == Domain.Enums.ParkingSessionStatus.Completed ? session.BookingCompleted : null,
            PeakSurchargeVnd: session.PeakSurchargeVnd,
            PeakLines: CompletedPeakLines(session),
            CheckoutPaymentStatus: session.CheckoutPaymentStatus);
    }

    /// <summary>
    /// Duration text of a session (to its exit, or to now while open) without computing the fee: list screens map many
    /// rows and the segmented fee of a long stay is not free (review L1).
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>"HHh MMm", at least one minute as before.</returns>
    internal static string DurationText(ParkingSession session)
    {
        var minutes = Math.Ceiling(((session.ExitTimeUtc ?? DateTime.UtcNow) - session.EntryTimeUtc).TotalMinutes);
        return SegmentedFeeCalculator.FormatDuration((int)Math.Clamp(minutes, 1, SegmentedFeeCalculator.MaxStayMinutes));
    }

    /// <summary>
    /// Peak lines of a completed session, recomputed from the snapshot at its exit time only when it recorded a
    /// surcharge; null while it is open.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>The lines (empty when no surcharge), or null for an open session.</returns>
    internal static IReadOnlyList<PeakLineDto>? CompletedPeakLines(ParkingSession session)
    {
        if (session.Status != Domain.Enums.ParkingSessionStatus.Completed || session.ExitTimeUtc is not { } exit)
        {
            return null;
        }

        return session.PeakSurchargeVnd is > 0 && session.PeakWindowsJson != null
            ? PeakLineDto.FromAll(session.CalculateFeeAt(exit).PeakLines)
            : [];
    }

    public long TotalFee => TotalFeeVnd;
    public string CheckInDate => EntryDate;
    public string CheckInTime => EntryTime;
    public string? CheckOutDate => ExitDate;
    public string? CheckOutTime => ExitTime;
}

/// <summary>
/// Data transfer object representing a session history item.
/// </summary>
public sealed record SessionHistoryItemDto(
    Guid Id,
    string SessionCode,
    string EntryLicensePlate,
    string? ExitLicensePlate,
    string SlotCode,
    string VehicleType,
    string CheckInDate,
    string CheckInTime,
    string? CheckOutDate,
    string? CheckOutTime,
    string TotalDuration,
    long TotalFee,
    string Status,
    string? CheckInStaffName,
    string? CheckOutStaffName,
    double EntryConfidence,
    double? ExitConfidence,
    bool? IsPlateMatched,
    string? EntryFullImageUrl,
    string? EntryCroppedPlateUrl,
    string? ExitFullImageUrl,
    string? ExitCroppedPlateUrl,
    DateTime? CheckInTimeUtc = null,
    DateTime? CheckOutTimeUtc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReservationId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TicketType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? FeePendingReconciliation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? SlotReleased = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? BookingCompleted = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PeakSurchargeVnd = null,
    bool HasLostTicket = false)
{
    /// <summary>
    /// Creates a <see cref="SessionHistoryItemDto"/> from a <see cref="ParkingSession"/> entity.
    /// </summary>
    /// <param name="session">The parking session entity.</param>
    /// <param name="hasLostTicket">True when the session has at least one lost-ticket document row.</param>
    /// <returns>A populated <see cref="SessionHistoryItemDto"/> instance.</returns>
    public static SessionHistoryItemDto From(ParkingSession session, bool hasLostTicket = false)
    {
        var (entryDate, entryTime) = ParkingSessionDto.FormatVietnamDateTime(session.EntryTimeUtc);
        string? exitDate = null;
        string? exitTime = null;
        if (session.ExitTimeUtc.HasValue)
        {
            (exitDate, exitTime) = ParkingSessionDto.FormatVietnamDateTime(session.ExitTimeUtc.Value);
        }

        return new SessionHistoryItemDto(
            Id: session.Id,
            SessionCode: session.SessionCode,
            EntryLicensePlate: session.EntryLicensePlate,
            ExitLicensePlate: session.ExitLicensePlate,
            SlotCode: session.SlotCode,
            VehicleType: session.VehicleType,
            CheckInDate: entryDate,
            CheckInTime: entryTime,
            CheckOutDate: exitDate,
            CheckOutTime: exitTime,
            TotalDuration: ParkingSessionDto.DurationText(session),
            TotalFee: session.TotalFeeVnd,
            Status: session.Status.ToString(),
            CheckInStaffName: session.CheckInStaffName,
            CheckOutStaffName: session.CheckOutStaffName,
            EntryConfidence: session.EntryConfidence,
            ExitConfidence: session.ExitConfidence,
            IsPlateMatched: session.IsPlateMatched,
            EntryFullImageUrl: !string.IsNullOrWhiteSpace(session.EntryFullImagePath)
                ? $"/api/v1/sessions/{session.Id}/images/entry-full"
                : null,
            EntryCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.EntryCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/entry-plate"
                : null,
            ExitFullImageUrl: !string.IsNullOrWhiteSpace(session.ExitFullImagePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-full"
                : null,
            ExitCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.ExitCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-plate"
                : null,
            CheckInTimeUtc: session.EntryTimeUtc,
            CheckOutTimeUtc: session.ExitTimeUtc,
            ReservationId: session.ReservationId,
            TicketType: SessionTicketTypes.From(session.ReservationId),
            FeePendingReconciliation: session.FeePendingReconciliation ? true : null,
            SlotReleased: session.Status == Domain.Enums.ParkingSessionStatus.Completed ? session.SlotReleased : null,
            BookingCompleted: session.Status == Domain.Enums.ParkingSessionStatus.Completed ? session.BookingCompleted : null,
            PeakSurchargeVnd: session.PeakSurchargeVnd,
            HasLostTicket: hasLostTicket || (!string.IsNullOrWhiteSpace(session.Notes) && session.Notes.Contains("Khách mất vé:", StringComparison.OrdinalIgnoreCase)));
    }

    public long TotalFeeVnd => TotalFee;
    public string EntryDate => CheckInDate;
    public string EntryTime => CheckInTime;
    public string? ExitDate => CheckOutDate;
    public string? ExitTime => CheckOutTime;
}

/// <summary>
/// Data transfer object for paged session history query results.
/// </summary>
public sealed record PagedSessionHistoryDto(
    IReadOnlyList<SessionHistoryItemDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages)
{
    public int PageNumber => Page;
}

/// <summary>
/// Detailed data transfer object representing a parking session.
/// </summary>
public sealed record ParkingSessionDetailDto(
    Guid Id,
    string SessionCode,
    Guid ParkingLotId,
    Guid SlotId,
    string SlotCode,
    string VehicleType,
    string? BodyType,
    string Status,
    string EntryLicensePlate,
    double EntryConfidence,
    string EntryDate,
    string EntryTime,
    string? EntryFullImageUrl,
    string? EntryCroppedPlateUrl,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CheckInStaffId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckInStaffName,
    string? ExitLicensePlate,
    double? ExitConfidence,
    string? ExitDate,
    string? ExitTime,
    string? ExitFullImageUrl,
    string? ExitCroppedPlateUrl,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CheckOutStaffId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckOutStaffName,
    bool? IsPlateMatched,
    string TotalDuration,
    long TotalFeeVnd,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes,
    DateTime? EntryTimeUtc = null,
    DateTime? ExitTimeUtc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReservationId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TicketType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? FeePendingReconciliation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? SlotReleased = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? BookingCompleted = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PeakSurchargeVnd = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PeakLineDto>? PeakLines = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckoutPaymentStatus = null)
{
    /// <summary>
    /// Creates a <see cref="ParkingSessionDetailDto"/> from a <see cref="ParkingSession"/> entity.
    /// </summary>
    /// <param name="session">The parking session entity.</param>
    /// <returns>A populated <see cref="ParkingSessionDetailDto"/> instance.</returns>
    public static ParkingSessionDetailDto From(ParkingSession session)
    {
        var (entryDate, entryTime) = ParkingSessionDto.FormatVietnamDateTime(session.EntryTimeUtc);
        string? exitDate = null;
        string? exitTime = null;
        if (session.ExitTimeUtc.HasValue)
        {
            (exitDate, exitTime) = ParkingSessionDto.FormatVietnamDateTime(session.ExitTimeUtc.Value);
        }

        return new ParkingSessionDetailDto(
            Id: session.Id,
            SessionCode: session.SessionCode,
            ParkingLotId: session.ParkingLotId,
            SlotId: session.SlotId,
            SlotCode: session.SlotCode,
            VehicleType: session.VehicleType,
            BodyType: session.BodyType,
            Status: session.Status.ToString(),
            EntryLicensePlate: session.EntryLicensePlate,
            EntryConfidence: session.EntryConfidence,
            EntryDate: entryDate,
            EntryTime: entryTime,
            EntryFullImageUrl: !string.IsNullOrWhiteSpace(session.EntryFullImagePath)
                ? $"/api/v1/sessions/{session.Id}/images/entry-full"
                : null,
            EntryCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.EntryCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/entry-plate"
                : null,
            CheckInStaffId: session.CheckInStaffId,
            CheckInStaffName: session.CheckInStaffName,
            ExitLicensePlate: session.ExitLicensePlate,
            ExitConfidence: session.ExitConfidence,
            ExitDate: exitDate,
            ExitTime: exitTime,
            ExitFullImageUrl: !string.IsNullOrWhiteSpace(session.ExitFullImagePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-full"
                : null,
            ExitCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.ExitCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-plate"
                : null,
            CheckOutStaffId: session.CheckOutStaffId,
            CheckOutStaffName: session.CheckOutStaffName,
            IsPlateMatched: session.IsPlateMatched,
            TotalDuration: ParkingSessionDto.DurationText(session),
            TotalFeeVnd: session.TotalFeeVnd,
            Notes: session.Notes,
            EntryTimeUtc: session.EntryTimeUtc,
            ExitTimeUtc: session.ExitTimeUtc,
            ReservationId: session.ReservationId,
            TicketType: SessionTicketTypes.From(session.ReservationId),
            FeePendingReconciliation: session.FeePendingReconciliation ? true : null,
            SlotReleased: session.Status == Domain.Enums.ParkingSessionStatus.Completed ? session.SlotReleased : null,
            BookingCompleted: session.Status == Domain.Enums.ParkingSessionStatus.Completed ? session.BookingCompleted : null,
            PeakSurchargeVnd: session.PeakSurchargeVnd,
            PeakLines: ParkingSessionDto.CompletedPeakLines(session),
            CheckoutPaymentStatus: session.CheckoutPaymentStatus);
    }

    public long TotalFee => TotalFeeVnd;
    public string CheckInDate => EntryDate;
    public string CheckInTime => EntryTime;
    public string? CheckOutDate => ExitDate;
    public string? CheckOutTime => ExitTime;

    /// <summary>
    /// Returns a copy without the staff identifiers, staff names and operator notes,
    /// for the customer who owns the session.
    /// </summary>
    /// <returns>The session detail as a customer may see it.</returns>
    public ParkingSessionDetailDto ForCustomer() =>
        this with
        {
            CheckInStaffId = null,
            CheckInStaffName = null,
            CheckOutStaffId = null,
            CheckOutStaffName = null,
            Notes = null
        };
}
