using System.Text.Json.Serialization;
using MediatR;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Queries.LookupBookingForCheckIn;

/// <summary>
/// Result of looking up an active booking for a vehicle plate during check-in.
/// </summary>
/// <param name="HasActiveBooking">True when Booking Service reports a live booking for the plate and lot.</param>
/// <param name="ReservationId">The matched reservation ID, if any.</param>
/// <param name="SlotCode">The reserved slot code, if any.</param>
/// <param name="TicketType">The derived ticket type ("Đặt trước" or "Vé tháng"), or null for walk-in.</param>
/// <param name="IsParkedInOtherLot">True when the plate currently has an active parking session in another lot.</param>
/// <param name="ActiveLotName">Display name of the other lot where the vehicle is currently parked, if known.</param>
/// <param name="ActiveSlotCode">Slot code occupied in the same lot when already parked there; null when parked in another lot.</param>
/// <param name="BookingWarningCode">Structured warning code when no active booking matches (e.g. TOO_EARLY).</param>
/// <param name="BookingMessage">Reason no booking matched, when available.</param>
public sealed record BookingCheckInLookupDto(
    bool HasActiveBooking,
    Guid? ReservationId,
    string? SlotCode,
    string? TicketType,
    bool IsParkedInOtherLot = false,
    string? ActiveLotName = null,
    string? ActiveSlotCode = null,
    string? BookingWarningCode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BookingMessage = null);

/// <summary>
/// Query to check whether a typed or recognized plate has an active booking at the parking lot.
/// </summary>
/// <param name="Plate">License plate input from the check-in lane.</param>
/// <param name="ParkingLotId">Parking lot identifier.</param>
public sealed record LookupBookingForCheckInQuery(
    string Plate,
    Guid? ParkingLotId) : IRequest<BookingCheckInLookupDto>;

/// <summary>
/// Handles <see cref="LookupBookingForCheckInQuery"/> by querying Booking Service via gRPC
/// and verifying whether the vehicle already has an active session in another lot.
/// </summary>
public sealed class LookupBookingForCheckInQueryHandler(
    IPrepaidBookingLookup? prepaidBookings = null,
    IParkingSessionRepository? sessionRepository = null,
    IParkingLotGrpcGateway? parkingLotGateway = null) : IRequestHandler<LookupBookingForCheckInQuery, BookingCheckInLookupDto>
{
    /// <summary>
    /// Checks whether the vehicle is already parked in another lot and, otherwise, looks up an active booking for the given plate and parking lot.
    /// </summary>
    /// <param name="request">Query containing license plate and lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Booking lookup details including derived ticket type, slot code, and cross-lot active status.</returns>
    public async Task<BookingCheckInLookupDto> Handle(
        LookupBookingForCheckInQuery request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Plate)
            || !request.ParkingLotId.HasValue
            || request.ParkingLotId.Value == Guid.Empty)
        {
            return new BookingCheckInLookupDto(false, null, null, null);
        }

        var lotId = request.ParkingLotId.Value;

        string? sameLotActiveSlotCode = null;
        if (sessionRepository != null)
        {
            var normalizedPlate = LicensePlateNormalizer.Normalize(request.Plate);
            if (!string.IsNullOrWhiteSpace(normalizedPlate))
            {
                var activeSession = await sessionRepository.GetActiveByNormalizedPlateAsync(
                    normalizedPlate,
                    parkingLotId: null,
                    cancellationToken);

                if (activeSession != null)
                {
                    if (activeSession.ParkingLotId != lotId)
                    {
                        var activeLotName = parkingLotGateway != null
                            ? await parkingLotGateway.GetParkingLotNameAsync(activeSession.ParkingLotId, cancellationToken)
                            : null;

                        return new BookingCheckInLookupDto(
                            HasActiveBooking: false,
                            ReservationId: null,
                            SlotCode: null,
                            TicketType: null,
                            IsParkedInOtherLot: true,
                            ActiveLotName: activeLotName,
                            ActiveSlotCode: null);
                    }

                    sameLotActiveSlotCode = string.IsNullOrWhiteSpace(activeSession.SlotCode)
                        ? null
                        : activeSession.SlotCode;
                }
            }
        }

        if (prepaidBookings == null)
        {
            return new BookingCheckInLookupDto(false, null, null, null, ActiveSlotCode: sameLotActiveSlotCode);
        }

        var formattedPlate = LicensePlateNormalizer.FormatDisplay(request.Plate);
        var nowUtc = DateTime.UtcNow;
        var booking = await prepaidBookings.FindAsync(
            formattedPlate,
            lotId,
            nowUtc,
            cancellationToken);

        if (booking == null)
        {
            var explanation = await prepaidBookings.ExplainNoBookingSafeAsync(
                formattedPlate,
                lotId,
                nowUtc,
                cancellationToken);
            var isTooEarly = PrepaidBookingLookupExtensions.IsTooEarlyReason(explanation?.Reason, explanation?.Message);
            var warningCode = isTooEarly
                ? "TOO_EARLY"
                : explanation?.Reason;
            return new BookingCheckInLookupDto(
                HasActiveBooking: false,
                ReservationId: isTooEarly ? explanation?.ReservationId : null,
                SlotCode: isTooEarly && !string.IsNullOrWhiteSpace(explanation?.SlotCode) ? explanation.SlotCode : null,
                TicketType: isTooEarly ? explanation.ResolveEarlyTicketType() : null,
                ActiveSlotCode: sameLotActiveSlotCode,
                BookingWarningCode: string.IsNullOrWhiteSpace(warningCode) ? null : warningCode,
                BookingMessage: string.IsNullOrWhiteSpace(explanation?.Message) ? null : explanation.Message);
        }

        return new BookingCheckInLookupDto(
            HasActiveBooking: true,
            ReservationId: booking.ReservationId,
            SlotCode: booking.SlotCode,
            TicketType: SessionTicketTypes.From(booking.ReservationId, booking.BookingType),
            ActiveSlotCode: sameLotActiveSlotCode);
    }
}
