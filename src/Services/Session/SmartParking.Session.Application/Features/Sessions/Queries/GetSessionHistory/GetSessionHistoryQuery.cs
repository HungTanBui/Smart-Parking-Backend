using MediatR;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;

public sealed record GetSessionHistoryQuery(
    string? Search,
    string? Status,
    Guid? ParkingLotId,
    int PageNumber = 1,
    int PageSize = 20) : IRequest<PagedSessionHistoryDto>;

public class GetSessionHistoryQueryHandler : IRequestHandler<GetSessionHistoryQuery, PagedSessionHistoryDto>
{
    private readonly IParkingSessionRepository _sessionRepository;

    public GetSessionHistoryQueryHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    public async Task<PagedSessionHistoryDto> Handle(GetSessionHistoryQuery request, CancellationToken cancellationToken)
    {
        var (items, totalCount) = await _sessionRepository.GetHistoryPagedAsync(
            request.Search,
            request.Status,
            request.ParkingLotId,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        var dtos = items.Select(SessionHistoryItemDto.From).ToList();
        var safePageSize = Math.Clamp(request.PageSize, 1, 100);
        var totalPages = (int)Math.Ceiling((double)totalCount / safePageSize);

        return new PagedSessionHistoryDto(
            Items: dtos,
            TotalCount: totalCount,
            PageNumber: Math.Max(1, request.PageNumber),
            PageSize: safePageSize,
            TotalPages: Math.Max(1, totalPages));
    }
}
