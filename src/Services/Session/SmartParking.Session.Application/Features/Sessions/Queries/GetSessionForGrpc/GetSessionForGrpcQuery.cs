using MediatR;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionForGrpc;

public sealed record SessionGrpcDto(
    Guid SessionId,
    Guid? OwnerUserId,
    Guid ParkingLotId,
    string SlotCode,
    string VehicleIdentifier,
    string Status,
    DateTime EntryTimeUtc,
    DateTime? ExitTimeUtc,
    long TotalFeeVnd)
{
    public static SessionGrpcDto FromEntity(ParkingSession session) => new(
        session.Id,
        session.OwnerUserId,
        session.ParkingLotId,
        session.SlotCode,
        session.RegisteredVehicleId ?? session.EntryLicensePlate,
        session.Status.ToString(),
        session.EntryTimeUtc,
        session.ExitTimeUtc,
        session.TotalFeeVnd);
}

public sealed record GetSessionForGrpcQuery(Guid SessionId) : IRequest<SessionGrpcDto?>;

public sealed record HasActiveSessionByPlateQuery(string PlateNumber) : IRequest<bool>;

public sealed class GetSessionForGrpcHandler : IRequestHandler<GetSessionForGrpcQuery, SessionGrpcDto?>
{
    private readonly IParkingSessionRepository _sessionRepository;

    public GetSessionForGrpcHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    public async Task<SessionGrpcDto?> Handle(GetSessionForGrpcQuery request, CancellationToken cancellationToken)
    {
        var session = await _sessionRepository.GetByIdAsync(request.SessionId, cancellationToken);
        return session == null ? null : SessionGrpcDto.FromEntity(session);
    }
}

public sealed class HasActiveSessionByPlateHandler : IRequestHandler<HasActiveSessionByPlateQuery, bool>
{
    private readonly IParkingSessionRepository _sessionRepository;

    public HasActiveSessionByPlateHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    public async Task<bool> Handle(HasActiveSessionByPlateQuery request, CancellationToken cancellationToken)
    {
        var normalized = LicensePlateNormalizer.Normalize(request.PlateNumber);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        var session = await _sessionRepository.GetActiveByNormalizedPlateAsync(normalized, null, cancellationToken);
        return session != null;
    }
}

/// <summary>Booking id linked to the plate's active session (null for a walk-in or no session).</summary>
public sealed record GetActiveSessionReservationByPlateQuery(string PlateNumber) : IRequest<Guid?>;

public sealed class GetActiveSessionReservationByPlateHandler(IParkingSessionRepository sessionRepository)
    : IRequestHandler<GetActiveSessionReservationByPlateQuery, Guid?>
{
    public async Task<Guid?> Handle(GetActiveSessionReservationByPlateQuery request, CancellationToken cancellationToken)
    {
        var normalized = LicensePlateNormalizer.Normalize(request.PlateNumber);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        var session = await sessionRepository.GetActiveByNormalizedPlateAsync(normalized, null, cancellationToken);
        return session?.ReservationId;
    }
}

/// <summary>Query to fetch all distinct parking session IDs belonging to a parking lot.</summary>
/// <param name="ParkingLotId">Target parking lot ID.</param>
public sealed record GetLotSessionIdsForGrpcQuery(Guid ParkingLotId) : IRequest<IReadOnlyList<string>>;

/// <summary>Handles <see cref="GetLotSessionIdsForGrpcQuery"/> for payment revenue attribution.</summary>
public sealed class GetLotSessionIdsForGrpcHandler(IParkingSessionRepository sessionRepository)
    : IRequestHandler<GetLotSessionIdsForGrpcQuery, IReadOnlyList<string>>
{
    /// <summary>Returns distinct session ID strings associated with the target parking lot.</summary>
    /// <param name="request">Query containing the parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Distinct session ID strings.</returns>
    public async Task<IReadOnlyList<string>> Handle(
        GetLotSessionIdsForGrpcQuery request,
        CancellationToken cancellationToken)
    {
        var ids = await sessionRepository.GetSessionIdsByLotAsync(request.ParkingLotId, cancellationToken);
        return ids.Select(id => id.ToString()).ToList();
    }
}
