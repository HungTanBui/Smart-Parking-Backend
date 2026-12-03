using MediatR;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetMyActiveSessions;

/// <summary>Lists a customer's own open parking sessions.</summary>
public sealed record GetMyActiveSessionsQuery(Guid OwnerUserId) : IRequest<IReadOnlyList<MyActiveSessionDto>>;

/// <summary>Public summary of an open parking session owned by the current user.</summary>
public sealed record MyActiveSessionDto(
    string? VehicleCode,
    string LicensePlate,
    Guid LotId,
    string? LotName,
    string SlotCode,
    string EntryDate,
    string EntryTime,
    int DurationMinutes,
    string DurationFormatted);

/// <summary>Reads active sessions and their parking lot names for the vehicle page.</summary>
public sealed class GetMyActiveSessionsHandler(IParkingSessionRepository sessions, IParkingLotGrpcGateway lots)
    : IRequestHandler<GetMyActiveSessionsQuery, IReadOnlyList<MyActiveSessionDto>>
{
    /// <summary>Returns open sessions filtered by the authenticated vehicle owner.</summary>
    /// <param name="request">Query carrying the authenticated owner's ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Open parking sessions with location and duration.</returns>
    public async Task<IReadOnlyList<MyActiveSessionDto>> Handle(GetMyActiveSessionsQuery request, CancellationToken cancellationToken)
    {
        var active = await sessions.GetActiveByOwnerUserIdAsync(request.OwnerUserId, cancellationToken);
        var lotNames = await Task.WhenAll(active.Select(x => x.ParkingLotId).Distinct()
            .Select(async id => (Id: id, Name: await lots.GetParkingLotNameAsync(id, cancellationToken))));
        var lotNameById = lotNames.ToDictionary(x => x.Id, x => x.Name);
        var now = DateTime.UtcNow;

        return active.Select(session =>
        {
            var (date, time) = ParkingSessionDto.FormatVietnamDateTime(session.EntryTimeUtc);
            var minutes = (int)Math.Max(0, (now - session.EntryTimeUtc).TotalMinutes);
            return new MyActiveSessionDto(session.RegisteredVehicleId, session.EntryLicensePlate,
                session.ParkingLotId, lotNameById[session.ParkingLotId], session.SlotCode,
                date, time, minutes, ParkingSessionDto.DurationText(session));
        }).ToArray();
    }
}
