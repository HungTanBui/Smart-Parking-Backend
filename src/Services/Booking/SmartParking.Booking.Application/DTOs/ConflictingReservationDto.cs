using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Application.DTOs;

/// <summary>
/// The existing booking that blocks a new one. The client shows it and lets the driver cancel it first
/// (Owner 17/11: one car, one place per time window; guide the driver and make them cancel the old booking).
/// </summary>
public sealed record ConflictingReservationDto(
    Guid ReservationId,
    string ReservationCode,
    string? ParkingLotName,
    string SlotCode,
    string PlateNumber,
    string Status,
    DateTime StartTime,
    DateTime EndTime,
    bool CanCancel,
    int RefundPercent,
    string CancelNote)
{
    /// <summary>Same cut-offs as CancelReservationCommand: 15-minute check-in window, 1-hour full-refund window.</summary>
    public static ConflictingReservationDto From(Reservation r, DateTime nowUtc)
    {
        if (r.Status == ReservationStatus.Pending)
        {
            return Build(r, true, 0, "Vé chưa thanh toán: huỷ không mất tiền.");
        }

        if (nowUtc >= r.StartTime.AddMinutes(-15))
        {
            return Build(r, false, 0, "Vé đã trả và sắp đến giờ (dưới 15 phút) nên không huỷ được; hãy đặt khung giờ khác.");
        }

        return r.StartTime - nowUtc > TimeSpan.FromHours(1)
            ? Build(r, true, 100, "Huỷ bây giờ được hoàn 100% vào ví (tiền mặt hoàn tại quầy).")
            : Build(r, true, 0, "Huỷ bây giờ không được hoàn tiền vì còn dưới 1 giờ tới giờ bắt đầu.");
    }

    private static ConflictingReservationDto Build(Reservation r, bool canCancel, int percent, string note) =>
        new(r.Id, r.ReservationCode, r.ParkingLotName, r.SlotCode, r.PlateNumber, r.Status.ToString(),
            r.StartTime, r.EndTime, canCancel, percent, note);
}
