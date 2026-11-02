using MediatR;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;

public sealed record GetSessionHistoryQuery(
    string? Search,
    string? Status,
    Guid? ParkingLotId,
    int Page = 1,
    int PageSize = 20) : IRequest<PagedSessionHistoryDto>
{
    public int PageNumber => Page;
}

public class GetSessionHistoryQueryHandler : IRequestHandler<GetSessionHistoryQuery, PagedSessionHistoryDto>
{
    private readonly IParkingSessionRepository _sessionRepository;

    public GetSessionHistoryQueryHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    public async Task<PagedSessionHistoryDto> Handle(GetSessionHistoryQuery request, CancellationToken cancellationToken)
    {
        var safePage = request.Page < 1 ? 1 : request.Page;
        var safePageSize = Math.Clamp(request.PageSize, 1, 50);

        var (items, totalCount) = await _sessionRepository.GetHistoryPagedAsync(
            request.Search,
            request.Status,
            request.ParkingLotId,
            safePage,
            safePageSize,
            cancellationToken);

        var dtos = items.Select(SessionHistoryItemDto.From).ToList();
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling((double)totalCount / safePageSize);

        return new PagedSessionHistoryDto(
            Items: dtos,
            TotalCount: totalCount,
            Page: safePage,
            PageSize: safePageSize,
            TotalPages: Math.Max(1, totalPages));
    }
}
