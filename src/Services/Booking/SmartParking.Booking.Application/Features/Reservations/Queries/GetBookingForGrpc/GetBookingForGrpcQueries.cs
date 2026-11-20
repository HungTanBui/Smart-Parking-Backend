using MediatR;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;

public sealed record BookingForGrpcDto(
    Guid ReservationId,
    string ReservationCode,
    Guid UserId,
    Guid ParkingLotId,
    Guid SlotId,
    string SlotCode,
    string PlateNumber,
    string Status,
    long TotalAmount,
    bool IsHoldExpired,
    DateTime HoldExpiresAt,
    DateTime StartTime,
    DateTime EndTime,
    DateTime? CancelledAt = null,
    int? CancellationRefundPercent = null);

/// <summary>The booking a plate can enter a lot with now.</summary>
/// <param name="ReservationId">Booking id.</param>
/// <param name="SlotId">Booked slot.</param>
/// <param name="SlotCode">Booked slot code.</param>
/// <param name="UserId">Customer.</param>
/// <param name="StartTime">Start (UTC).</param>
/// <param name="EndTime">End (UTC); for a monthly pass, the day it stops covering stays.</param>
/// <param name="TotalAmount">Amount prepaid (VND).</param>
/// <param name="ReservationCode">Code shown to the customer.</param>
/// <param name="BookingType">"Hourly" or "Monthly".</param>
public sealed record ActiveBookingForCheckInDto(
    Guid ReservationId,
    Guid SlotId,
    string SlotCode,
    Guid UserId,
    DateTime StartTime,
    DateTime EndTime,
    long TotalAmount = 0,
    string ReservationCode = "",
    string BookingType = "Hourly");

public sealed record GetBookingForGrpcQuery(Guid ReservationId) : IRequest<BookingForGrpcDto?>;

/// <summary>
/// Looks up the confirmed booking of a plate in a lot around <paramref name="AtUtc"/> (now when null).
/// Session passes the vehicle's entry time at check-out so an overstay still finds the booking.
/// </summary>
public sealed record CheckActiveBookingForCheckInQuery(string PlateNumber, Guid ParkingLotId, DateTime? AtUtc = null) : IRequest<ActiveBookingForCheckInDto?>;

public sealed record HasActiveBookingByPlateQuery(string PlateNumber) : IRequest<bool>;

public sealed class GetBookingForGrpcHandler : IRequestHandler<GetBookingForGrpcQuery, BookingForGrpcDto?>
{
    private readonly IReservationRepository _reservationRepository;

    public GetBookingForGrpcHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    public async Task<BookingForGrpcDto?> Handle(GetBookingForGrpcQuery request, CancellationToken cancellationToken)
    {
        var entity = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (entity == null)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        return new BookingForGrpcDto(
            entity.Id,
            entity.ReservationCode,
            entity.UserId,
            entity.ParkingLotId,
            entity.SlotId,
            entity.SlotCode,
            entity.PlateNumber,
            entity.Status.ToString(),
            entity.TotalAmount,
            entity.IsHoldExpired(now),
            entity.HoldExpiresAt,
            entity.StartTime,
            entity.EndTime,
            entity.CancelledAt,
            entity.CancellationRefundPercent);
    }
}

public sealed class CheckActiveBookingForCheckInHandler : IRequestHandler<CheckActiveBookingForCheckInQuery, ActiveBookingForCheckInDto?>
{
    private readonly IReservationRepository _reservationRepository;

    public CheckActiveBookingForCheckInHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    /// <summary>
    /// Looks up the active confirmed reservation matching a vehicle plate at a parking lot.
    /// </summary>
    /// <param name="request">Query containing the plate number, lot identifier, and optional lookup timestamp.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active booking details including booking type, or null if none exists.</returns>
    public async Task<ActiveBookingForCheckInDto?> Handle(CheckActiveBookingForCheckInQuery request, CancellationToken cancellationToken)
    {
        var booking = await _reservationRepository.GetActiveConfirmedForPlateAsync(
            request.PlateNumber,
            request.ParkingLotId,
            request.AtUtc ?? DateTime.UtcNow,
            cancellationToken);

        if (booking == null)
        {
            return null;
        }

        return new ActiveBookingForCheckInDto(
            booking.Id,
            booking.SlotId,
            booking.SlotCode,
            booking.UserId,
            booking.StartTime,
            booking.EndTime,
            booking.TotalAmount,
            booking.ReservationCode,
            booking.BookingType.ToString());
    }
}

public sealed class HasActiveBookingByPlateHandler : IRequestHandler<HasActiveBookingByPlateQuery, bool>
{
    private readonly IReservationRepository _reservationRepository;

    public HasActiveBookingByPlateHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    public Task<bool> Handle(HasActiveBookingByPlateQuery request, CancellationToken cancellationToken)
    {
        return _reservationRepository.HasActiveReservationForPlateAsync(
            request.PlateNumber,
            DateTime.UtcNow,
            cancellationToken);
    }
}

