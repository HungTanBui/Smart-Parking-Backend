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

/// <summary>Reads one page of session history and flags the sessions that reported a lost ticket.</summary>
/// <param name="sessionRepository">Sessions and their lost-ticket document rows.</param>
public class GetSessionHistoryQueryHandler : IRequestHandler<GetSessionHistoryQuery, PagedSessionHistoryDto>
{
    private readonly IParkingSessionRepository _sessionRepository;

    /// <summary>Creates the handler.</summary>
    /// <param name="sessionRepository">Sessions and their lost-ticket document rows.</param>
    public GetSessionHistoryQueryHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    /// <summary>Loads the requested page and marks which sessions have lost-ticket documents.</summary>
    /// <param name="request">Search, status and lot filters plus paging.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The page with its total count.</returns>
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

        // One extra query for the whole page instead of a lookup per row.
        var withLostTicket = await _sessionRepository.GetSessionIdsWithLostTicketAsync(
            items.Select(x => x.Id).ToList(),
            cancellationToken);

        var dtos = items.Select(x => SessionHistoryItemDto.From(x, withLostTicket.Contains(x.Id))).ToList();
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling((double)totalCount / safePageSize);

        return new PagedSessionHistoryDto(
            Items: dtos,
            TotalCount: totalCount,
            Page: safePage,
            PageSize: safePageSize,
            TotalPages: Math.Max(1, totalPages));
    }
}
