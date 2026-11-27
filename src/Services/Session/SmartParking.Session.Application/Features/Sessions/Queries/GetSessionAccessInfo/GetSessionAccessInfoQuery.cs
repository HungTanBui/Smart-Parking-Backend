using MediatR;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionAccessInfo;

/// <summary>
/// The fields needed to decide who may read a session: its lot and its registered owner.
/// </summary>
/// <param name="ParkingLotId">The lot the session belongs to.</param>
/// <param name="OwnerUserId">The owner of the registered vehicle, or null for a walk-in vehicle.</param>
public sealed record SessionAccessInfo(Guid ParkingLotId, Guid? OwnerUserId);

/// <summary>
/// Reads the access fields of a session before its detail or images are returned.
/// </summary>
/// <param name="SessionId">The session ID.</param>
public sealed record GetSessionAccessInfoQuery(Guid SessionId) : IRequest<SessionAccessInfo>;

/// <summary>
/// Handler for <see cref="GetSessionAccessInfoQuery"/>.
/// </summary>
public class GetSessionAccessInfoQueryHandler : IRequestHandler<GetSessionAccessInfoQuery, SessionAccessInfo>
{
    private readonly IParkingSessionRepository _sessionRepository;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="sessionRepository">Sessions.</param>
    public GetSessionAccessInfoQueryHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    /// <summary>
    /// Loads the session and returns its lot and owner.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The access fields of the session.</returns>
    /// <exception cref="NotFoundException">The session does not exist (404).</exception>
    public async Task<SessionAccessInfo> Handle(GetSessionAccessInfoQuery request, CancellationToken cancellationToken)
    {
        var session = await _sessionRepository.GetByIdAsync(request.SessionId, cancellationToken)
            ?? throw new NotFoundException(ErrorCodes.MSG_SESSION_DETAIL_NOT_FOUND);

        return new SessionAccessInfo(session.ParkingLotId, session.OwnerUserId);
    }
}
