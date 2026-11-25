using MediatR;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;

/// <summary>
/// Looks up an active session by walk-in ticket number, license plate or slot code, in that order.
/// </summary>
/// <param name="LicensePlate">The license plate.</param>
/// <param name="SlotCode">The slot code.</param>
/// <param name="ParkingLotId">The lot to search in.</param>
/// <param name="TicketNumber">The walk-in ticket number (whole session code or its last six characters).</param>
public sealed record GetActiveSessionByPlateQuery(
    string? LicensePlate,
    string? SlotCode = null,
    Guid? ParkingLotId = null,
    string? TicketNumber = null) : IRequest<ParkingSessionDto?>;

public class GetActiveSessionByPlateQueryHandler : IRequestHandler<GetActiveSessionByPlateQuery, ParkingSessionDto?>
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly ISessionImageStorage _imageStorage;
    private readonly IPrepaidBookingLookup? _prepaidBookings;

    /// <summary>Initializes the active session lookup.</summary>
    /// <param name="sessionRepository">The repository of parking sessions.</param>
    /// <param name="imageStorage">The storage for entry images.</param>
    /// <param name="prepaidBookings">The optional booking lookup used to resolve ticket types.</param>
    public GetActiveSessionByPlateQueryHandler(
        IParkingSessionRepository sessionRepository,
        ISessionImageStorage imageStorage,
        IPrepaidBookingLookup? prepaidBookings = null)
    {
        _sessionRepository = sessionRepository;
        _imageStorage = imageStorage;
        _prepaidBookings = prepaidBookings;
    }

    /// <summary>Finds the active session by plate or slot and resolves its ticket type and entry images.</summary>
    /// <param name="request">The plate or slot and optional parking lot to search.</param>
    /// <param name="cancellationToken">Cancellation token for the lookup.</param>
    /// <returns>The matched session with its entry images, or null if none matches.</returns>
    public async Task<ParkingSessionDto?> Handle(GetActiveSessionByPlateQuery request, CancellationToken cancellationToken)
    {
        ParkingSession? session = null;

        if (!string.IsNullOrWhiteSpace(request.TicketNumber))
        {
            // A ticket number is exact: when it is given, do not fall back to the plate or slot of another car.
            session = await _sessionRepository.GetActiveByTicketNumberAsync(
                request.TicketNumber,
                request.ParkingLotId,
                cancellationToken);
            return session == null ? null : await ToDtoAsync(session, cancellationToken);
        }

        var normalized = LicensePlateNormalizer.Normalize(request.LicensePlate);
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            session = await _sessionRepository.GetActiveByNormalizedPlateAsync(
                normalized,
                request.ParkingLotId,
                cancellationToken);
        }

        if (session == null && !string.IsNullOrWhiteSpace(request.SlotCode))
        {
            session = await _sessionRepository.GetActiveBySlotCodeAsync(
                request.SlotCode,
                request.ParkingLotId,
                cancellationToken);
        }

        if (session == null)
        {
            return null;
        }

        return await ToDtoAsync(session, cancellationToken);
    }

    /// <summary>
    /// Maps a session with its ticket type and stored entry photos.
    /// </summary>
    /// <param name="session">The active session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The DTO.</returns>
    private async Task<ParkingSessionDto> ToDtoAsync(ParkingSession session, CancellationToken cancellationToken)
    {
        var dto = ParkingSessionDto.From(session);
        var booking = await _prepaidBookings.FindMatchingAsync(session, cancellationToken, untilUtc: DateTime.UtcNow);
        if (booking != null)
        {
            dto = dto with
            {
                TicketType = SessionTicketTypes.From(booking.ReservationId, booking.BookingType)
            };
        }

        var storedEntryFull = !string.IsNullOrWhiteSpace(session.EntryFullImagePath)
            ? await _imageStorage.DownloadAsync(session.EntryFullImagePath, cancellationToken)
            : null;
        var storedEntryPlate = !string.IsNullOrWhiteSpace(session.EntryCroppedPlatePath)
            ? await _imageStorage.DownloadAsync(session.EntryCroppedPlatePath, cancellationToken)
            : storedEntryFull;

        if (storedEntryFull != null)
        {
            dto = dto with
            {
                EntryFullImageUrl = $"data:{storedEntryFull.ContentType};base64,{Convert.ToBase64String(storedEntryFull.Bytes)}",
                EntryCroppedPlateUrl = storedEntryPlate != null
                    ? $"data:{storedEntryPlate.ContentType};base64,{Convert.ToBase64String(storedEntryPlate.Bytes)}"
                    : $"data:{storedEntryFull.ContentType};base64,{Convert.ToBase64String(storedEntryFull.Bytes)}"
            };
        }

        return dto;
    }
}
