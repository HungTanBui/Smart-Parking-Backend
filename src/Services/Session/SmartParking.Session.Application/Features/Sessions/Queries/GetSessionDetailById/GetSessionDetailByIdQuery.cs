using MediatR;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionDetailById;

public sealed record GetSessionDetailByIdQuery(Guid SessionId) : IRequest<ParkingSessionDetailDto>;

public class GetSessionDetailByIdQueryHandler : IRequestHandler<GetSessionDetailByIdQuery, ParkingSessionDetailDto>
{
    private readonly IParkingSessionRepository _sessionRepository;

    public GetSessionDetailByIdQueryHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    public async Task<ParkingSessionDetailDto> Handle(GetSessionDetailByIdQuery request, CancellationToken cancellationToken)
    {
        var session = await _sessionRepository.GetByIdAsync(request.SessionId, cancellationToken)
            ?? throw new NotFoundException($"Không tìm thấy phiên đỗ xe '{request.SessionId}'.");

        return ParkingSessionDetailDto.From(session);
    }
}
