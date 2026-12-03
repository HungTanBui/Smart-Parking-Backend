using System.Globalization;
using MediatR;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;

/// <summary>
/// Why a plate has no booking it can enter a lot with now, so the gate staff can tell the driver (US-5.1).
/// Only asked after <see cref="CheckActiveBookingForCheckInQuery"/> found nothing.
/// </summary>
/// <param name="PlateNumber">Plate read at the gate.</param>
/// <param name="ParkingLotId">Lot of the gate.</param>
/// <param name="AtUtc">When the vehicle arrives (now when null).</param>
public sealed record ExplainNoBookingForEntryQuery(string PlateNumber, Guid ParkingLotId, DateTime? AtUtc = null) : IRequest<NoBookingReasonDto>;

/// <summary>Why a plate cannot use a booking at the gate.</summary>
/// <param name="Reason">OTHER_LOT, TOO_EARLY, USED, ENDED, NOT_PAID, or empty when the plate has no booking near now.</param>
/// <param name="Message">Vietnamese sentence for the gate staff; empty with the reason.</param>
/// <param name="ReservationId">Matched future reservation ID when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="ReservationCode">Matched future reservation code when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="SlotId">Reserved slot ID when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="SlotCode">Reserved slot code when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="BookingType">Booking type ("Hourly" or "Monthly") when <see cref="Reason"/> is TOO_EARLY.</param>
/// <param name="StartTimeUtc">Scheduled start time (UTC) when <see cref="Reason"/> is TOO_EARLY.</param>
public sealed record NoBookingReasonDto(
    string Reason,
    string Message,
    Guid? ReservationId = null,
    string? ReservationCode = null,
    Guid? SlotId = null,
    string? SlotCode = null,
    string? BookingType = null,
    DateTime? StartTimeUtc = null)
{
    /// <summary>The plate has no booking near now: a plain walk-in.</summary>
    public static readonly NoBookingReasonDto None = new(string.Empty, string.Empty);
}

/// <summary>
/// Handles <see cref="ExplainNoBookingForEntryQuery"/>: looks at the plate's bookings from a week before to a day after
/// the arrival and names the first problem, bookings of this lot first.
/// </summary>
public sealed class ExplainNoBookingForEntryHandler : IRequestHandler<ExplainNoBookingForEntryQuery, NoBookingReasonDto>
{
    /// <summary>How early a booked vehicle may enter; the same window <see cref="IReservationRepository.GetActiveConfirmedForPlateAsync"/> uses.</summary>
    public const int EarlyEntryMinutes = 15;

    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private readonly IReservationRepository _reservations;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="reservations">Reservation repository.</param>
    public ExplainNoBookingForEntryHandler(IReservationRepository reservations)
    {
        _reservations = reservations;
    }

    /// <summary>
    /// Names the first reason in this order: a booking here that starts later, one not paid yet, one already used,
    /// one that has ended, then a booking running at another lot.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reason, or <see cref="NoBookingReasonDto.None"/>.</returns>
    public async Task<NoBookingReasonDto> Handle(ExplainNoBookingForEntryQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.PlateNumber))
        {
            return NoBookingReasonDto.None;
        }

        var now = request.AtUtc ?? DateTime.UtcNow;
        var near = await _reservations.GetNearForPlateAsync(request.PlateNumber, now.AddDays(-7), now.AddDays(1), cancellationToken);
        var here = near.Where(r => r.ParkingLotId == request.ParkingLotId).ToList();

        if (here.Where(r => r.Status == ReservationStatus.Confirmed && r.StartTime > now.AddMinutes(EarlyEntryMinutes))
                .OrderBy(r => r.StartTime).FirstOrDefault() is { } later)
        {
            return new(
                "TOO_EARLY",
                $"{Name(later)} {later.ReservationCode} bắt đầu lúc {Local(later.StartTime)}; xe chỉ được vào sớm tối đa {EarlyEntryMinutes} phút.",
                ReservationId: later.Id,
                ReservationCode: later.ReservationCode,
                SlotId: later.SlotId,
                SlotCode: later.SlotCode,
                BookingType: later.BookingType.ToString(),
                StartTimeUtc: DateTime.SpecifyKind(later.StartTime, DateTimeKind.Utc));
        }

        if (here.FirstOrDefault(r => r.Status == ReservationStatus.Pending && r.EndTime >= now) is { } unpaid)
        {
            return new("NOT_PAID", $"{Name(unpaid)} {unpaid.ReservationCode} chưa được thanh toán.");
        }

        if (here.FirstOrDefault(r => r.Status == ReservationStatus.Completed && r.EndTime >= now) is { } used)
        {
            return new("USED", $"{Name(used)} {used.ReservationCode} đã dùng cho một lượt gửi trước đó.");
        }

        if (here.Where(r => r.EndTime < now && r.Status is ReservationStatus.Confirmed or ReservationStatus.Completed or ReservationStatus.Expired)
                .OrderByDescending(r => r.EndTime).FirstOrDefault() is { } ended)
        {
            return new("ENDED", ended.BookingType == BookingType.Monthly
                ? $"Vé tháng {ended.ReservationCode} đã hết hạn lúc {Local(ended.EndTime)}."
                : $"Đặt chỗ {ended.ReservationCode} đã hết giờ lúc {Local(ended.EndTime)}.");
        }

        if (near.FirstOrDefault(r => r.ParkingLotId != request.ParkingLotId && r.Status == ReservationStatus.Confirmed &&
                                     r.StartTime <= now.AddMinutes(EarlyEntryMinutes) && r.EndTime >= now) is { } elsewhere)
        {
            var lot = string.IsNullOrWhiteSpace(elsewhere.ParkingLotName) ? "một bãi khác" : elsewhere.ParkingLotName;
            return new("OTHER_LOT", $"Xe có {Name(elsewhere).ToLowerInvariant()} {elsewhere.ReservationCode} ở {lot}, không phải bãi này.");
        }

        return NoBookingReasonDto.None;
    }

    /// <summary>
    /// "Vé tháng" or "Đặt chỗ".
    /// </summary>
    /// <param name="reservation">The booking.</param>
    /// <returns>The name.</returns>
    private static string Name(Reservation reservation) => reservation.BookingType == BookingType.Monthly ? "Vé tháng" : "Đặt chỗ";

    /// <summary>
    /// A UTC time as Vietnam "HH:mm dd/MM/yyyy".
    /// </summary>
    /// <param name="utc">The time (UTC).</param>
    /// <returns>The text.</returns>
    private static string Local(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).Add(VietnamOffset).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);
}
