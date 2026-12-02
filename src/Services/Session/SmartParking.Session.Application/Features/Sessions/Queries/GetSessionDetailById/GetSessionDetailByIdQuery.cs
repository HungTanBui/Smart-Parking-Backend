using MediatR;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionDetailById;

/// <summary>
/// Query to retrieve detailed information for a parking session by ID.
/// </summary>
/// <param name="SessionId">The unique identifier of the parking session.</param>
/// <param name="CallerRole">Optional caller role; customer callers omit internal staff identifiers, names, and notes.</param>
public sealed record GetSessionDetailByIdQuery(Guid SessionId, string? CallerRole = null) : IRequest<ParkingSessionDetailDto>;

/// <summary>
/// Handles <see cref="GetSessionDetailByIdQuery"/>.
/// </summary>
public class GetSessionDetailByIdQueryHandler : IRequestHandler<GetSessionDetailByIdQuery, ParkingSessionDetailDto>
{
    private readonly IParkingSessionRepository _sessionRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetSessionDetailByIdQueryHandler"/> class.
    /// </summary>
    /// <param name="sessionRepository">The parking session repository.</param>
    public GetSessionDetailByIdQueryHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    /// <summary>
    /// Loads the session detail and strips internal staff fields when the caller is a customer.
    /// </summary>
    /// <param name="request">The session detail query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session detail DTO.</returns>
    public async Task<ParkingSessionDetailDto> Handle(GetSessionDetailByIdQuery request, CancellationToken cancellationToken)
    {
        var session = await _sessionRepository.GetByIdAsync(request.SessionId, cancellationToken)
            ?? throw new NotFoundException($"Không tìm thấy phiên đỗ xe '{request.SessionId}'.");

        var dto = ParkingSessionDetailDto.From(session);
        return SessionRoles.Is(request.CallerRole, SessionRoles.User)
            ? dto.ForCustomer()
            : dto;
    }
}
