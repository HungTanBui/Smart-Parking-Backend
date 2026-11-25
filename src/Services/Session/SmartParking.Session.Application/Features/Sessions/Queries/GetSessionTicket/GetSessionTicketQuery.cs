using MediatR;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionTicket;

/// <summary>
/// The parking ticket of a session, shown or printed for a walk-in driver at the entry (US-5.5).
/// </summary>
/// <param name="SessionId">The session.</param>
public sealed record GetSessionTicketQuery(Guid SessionId) : IRequest<SessionTicketDto>;

/// <summary>
/// A parking ticket: the number the driver shows at the exit, the car, the slot and the lot's prices locked at entry.
/// </summary>
/// <param name="SessionId">The session.</param>
/// <param name="TicketNumber">The whole ticket number (session code).</param>
/// <param name="ShortNumber">Its last six characters, enough to find the car at the exit.</param>
/// <param name="ParkingLotId">The lot.</param>
/// <param name="ParkingLotName">The lot name, or null when the parking service cannot be reached.</param>
/// <param name="LicensePlate">The plate read at the entry.</param>
/// <param name="SlotCode">The slot.</param>
/// <param name="EntryTimeUtc">Entry time (UTC).</param>
/// <param name="EntryDate">Entry date in Vietnam time (dd-MM-yyyy).</param>
/// <param name="EntryTime">Entry time in Vietnam time (HH:mm:ss).</param>
/// <param name="TicketType">"Vãng lai", "Đặt trước" or "Vé tháng".</param>
/// <param name="Status">Session status.</param>
/// <param name="FirstBlockMinutes">Length of the first block.</param>
/// <param name="FirstBlockPriceVnd">Price of the first block.</param>
/// <param name="HourlyPriceVnd">Price of each following hour.</param>
/// <param name="OvernightFeeVnd">Overnight fee.</param>
public sealed record SessionTicketDto(
    Guid SessionId,
    string TicketNumber,
    string ShortNumber,
    Guid ParkingLotId,
    string? ParkingLotName,
    string LicensePlate,
    string SlotCode,
    DateTime EntryTimeUtc,
    string EntryDate,
    string EntryTime,
    string TicketType,
    string Status,
    int FirstBlockMinutes,
    long FirstBlockPriceVnd,
    long HourlyPriceVnd,
    long OvernightFeeVnd);

/// <summary>Handles <see cref="GetSessionTicketQuery"/>.</summary>
public sealed class GetSessionTicketQueryHandler : IRequestHandler<GetSessionTicketQuery, SessionTicketDto>
{
    /// <summary>Label of a walk-in ticket.</summary>
    public const string WalkIn = "Vãng lai";

    private readonly IParkingSessionRepository _sessions;
    private readonly IParkingLotGrpcGateway _parkingLots;
    private readonly IPrepaidBookingLookup? _prepaidBookings;

    /// <summary>
    /// Initializes the handler.
    /// </summary>
    /// <param name="sessions">Session storage.</param>
    /// <param name="parkingLots">Parking service, for the lot name.</param>
    /// <param name="prepaidBookings">Booking service, to tell a booked or monthly stay from a walk-in.</param>
    public GetSessionTicketQueryHandler(
        IParkingSessionRepository sessions,
        IParkingLotGrpcGateway parkingLots,
        IPrepaidBookingLookup? prepaidBookings = null)
    {
        _sessions = sessions;
        _parkingLots = parkingLots;
        _prepaidBookings = prepaidBookings;
    }

    /// <summary>
    /// Builds the ticket of a session. The lot name and booking check are best effort: the ticket is still issued
    /// without them.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ticket.</returns>
    /// <exception cref="NotFoundException">No such session (404).</exception>
    public async Task<SessionTicketDto> Handle(GetSessionTicketQuery request, CancellationToken cancellationToken)
    {
        var session = await _sessions.GetByIdAsync(request.SessionId, cancellationToken)
            ?? throw new NotFoundException(SessionMessages.TicketNotFound);

        var lotName = await _parkingLots.GetParkingLotNameAsync(session.ParkingLotId, cancellationToken);
        var booking = await _prepaidBookings.FindMatchingAsync(session, cancellationToken);
        var ticketType = SessionTicketTypes.From(booking?.ReservationId ?? session.ReservationId, booking?.BookingType) ?? WalkIn;
        var (date, time) = ParkingSessionDto.FormatVietnamDateTime(session.EntryTimeUtc);
        var code = session.SessionCode;

        return new SessionTicketDto(
            session.Id,
            code,
            code.Length > SessionTicketNumber.ShortLength ? code[^SessionTicketNumber.ShortLength..] : code,
            session.ParkingLotId,
            lotName,
            session.EntryLicensePlate,
            session.SlotCode,
            session.EntryTimeUtc,
            date,
            time,
            ticketType,
            session.Status.ToString(),
            session.FirstBlockMinutes,
            session.FirstBlockPriceVnd,
            session.HourlyPriceVnd,
            session.OvernightFeeVnd);
    }
}
