using MediatR;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionForGrpc;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByUser;

public sealed record GetActiveSessionByUserQuery(Guid UserId) : IRequest<SessionGrpcDto?>;

public sealed class GetActiveSessionByUserHandler : IRequestHandler<GetActiveSessionByUserQuery, SessionGrpcDto?>
{
    private readonly IParkingSessionRepository _sessionRepository;

    public GetActiveSessionByUserHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    public async Task<SessionGrpcDto?> Handle(GetActiveSessionByUserQuery request, CancellationToken cancellationToken)
    {
        var sessions = await _sessionRepository.GetByOwnerUserIdAsync(request.UserId, cancellationToken);
        // Only an open session counts: returning a finished one made callers think the user was still parked.
        var active = sessions.FirstOrDefault(s => s.Status == ParkingSessionStatus.Active);
        return active == null ? null : SessionGrpcDto.FromEntity(active);
    }
}

