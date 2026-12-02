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
    long TotalFeeVnd,
    bool CheckoutPaymentPending = false)
{
    /// <summary>Maps a session and its pending payment state for internal callers.</summary>
    /// <param name="session">The persisted session.</param>
    /// <returns>Session details for the gRPC response.</returns>
    public static SessionGrpcDto FromEntity(ParkingSession session) => new(
        session.Id,
        session.OwnerUserId,
        session.ParkingLotId,
        session.SlotCode,
        session.RegisteredVehicleId ?? session.EntryLicensePlate,
        session.Status.ToString(),
        session.EntryTimeUtc,
        session.ExitTimeUtc,
        session.TotalFeeVnd,
        session.CheckoutPaymentStatus == "Pending" || session.FeePendingReconciliation);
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

/// <summary>Query to check active session statuses for a batch of license plates in one database roundtrip.</summary>
/// <param name="PlateNumbers">License plates to evaluate.</param>
public sealed record GetActiveSessionsByPlatesQuery(IReadOnlyCollection<string> PlateNumbers)
    : IRequest<IReadOnlyDictionary<string, Guid?>>;

/// <summary>Handles <see cref="GetActiveSessionsByPlatesQuery"/> using a single batch repository lookup.</summary>
public sealed class GetActiveSessionsByPlatesHandler(IParkingSessionRepository sessionRepository)
    : IRequestHandler<GetActiveSessionsByPlatesQuery, IReadOnlyDictionary<string, Guid?>>
{
    /// <summary>
    /// Normalizes the requested plates and fetches active session reservation IDs keyed by normalized plate.
    /// </summary>
    /// <param name="request">Batch query containing license plates.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary mapping active normalized plates to their optional linked reservation ID.</returns>
    public async Task<IReadOnlyDictionary<string, Guid?>> Handle(
        GetActiveSessionsByPlatesQuery request,
        CancellationToken cancellationToken)
    {
        if (request.PlateNumbers == null || request.PlateNumbers.Count == 0)
        {
            return new Dictionary<string, Guid?>(StringComparer.OrdinalIgnoreCase);
        }

        var normalized = request.PlateNumbers
            .Select(LicensePlateNormalizer.Normalize)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (normalized.Length == 0)
        {
            return new Dictionary<string, Guid?>(StringComparer.OrdinalIgnoreCase);
        }

        return await sessionRepository.GetActiveReservationIdsByNormalizedPlatesAsync(normalized, cancellationToken);
    }
}

/// <summary>Session item owned by a parking lot with vehicle and entry classification metadata.</summary>
/// <param name="SessionId">Session ID string.</param>
/// <param name="LicensePlate">Vehicle license plate recorded on the session.</param>
/// <param name="VehicleType">Vehicle category.</param>
/// <param name="BodyType">Optional vehicle body or engine type.</param>
/// <param name="EntryAutoAccepted">True if recognized automatically; false if staff entered manually.</param>
/// <param name="HasReservation">True if checked in under a reservation.</param>
public sealed record LotSessionGrpcDto(
    string SessionId,
    string LicensePlate,
    string VehicleType,
    string BodyType,
    bool EntryAutoAccepted,
    bool HasReservation);

/// <summary>Query to fetch all distinct parking sessions belonging to a parking lot.</summary>
/// <param name="ParkingLotId">Target parking lot ID.</param>
public sealed record GetLotSessionIdsForGrpcQuery(Guid ParkingLotId) : IRequest<IReadOnlyList<LotSessionGrpcDto>>;

/// <summary>Handles <see cref="GetLotSessionIdsForGrpcQuery"/> for payment revenue attribution.</summary>
public sealed class GetLotSessionIdsForGrpcHandler(IParkingSessionRepository sessionRepository)
    : IRequestHandler<GetLotSessionIdsForGrpcQuery, IReadOnlyList<LotSessionGrpcDto>>
{
    /// <summary>Returns distinct session metadata items associated with the target parking lot.</summary>
    /// <param name="request">Query containing the parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Distinct <see cref="LotSessionGrpcDto"/> items.</returns>
    public async Task<IReadOnlyList<LotSessionGrpcDto>> Handle(
        GetLotSessionIdsForGrpcQuery request,
        CancellationToken cancellationToken)
    {
        var items = await sessionRepository.GetSessionReferenceMetadataByLotAsync(request.ParkingLotId, cancellationToken);
        return items
            .Select(s => new LotSessionGrpcDto(
                s.Id.ToString(),
                s.LicensePlate ?? string.Empty,
                s.VehicleType ?? string.Empty,
                s.BodyType ?? string.Empty,
                s.EntryAutoAccepted,
                s.HasReservation))
            .ToList();
    }
}
