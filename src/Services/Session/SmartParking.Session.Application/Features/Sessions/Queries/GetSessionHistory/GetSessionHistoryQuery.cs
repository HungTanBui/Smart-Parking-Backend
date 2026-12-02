using MediatR;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;

/// <summary>
/// Query to retrieve paginated parking session history with optional search, status filter, and server-side sorting.
/// </summary>
/// <param name="Search">Optional search query for license plate, session code, or slot code.</param>
/// <param name="Status">Optional status filter (Active, Completed, LostTicket).</param>
/// <param name="ParkingLotId">Optional parking lot identifier filter.</param>
/// <param name="Page">1-indexed page number.</param>
/// <param name="PageSize">Number of items per page (clamped 1..50).</param>
/// <param name="SortBy">Optional sort column (entryTime, exitTime, duration, fee).</param>
/// <param name="SortDir">Optional sort direction (asc, desc).</param>
public sealed record GetSessionHistoryQuery(
    string? Search,
    string? Status,
    Guid? ParkingLotId,
    int Page = 1,
    int PageSize = 20,
    string? SortBy = null,
    string? SortDir = null) : IRequest<PagedSessionHistoryDto>
{
    public int PageNumber => Page;
}

/// <summary>
/// Handles <see cref="GetSessionHistoryQuery"/> by loading matching session history rows with optional sorting and flagging lost-ticket sessions.
/// </summary>
public class GetSessionHistoryQueryHandler : IRequestHandler<GetSessionHistoryQuery, PagedSessionHistoryDto>
{
    private readonly IParkingSessionRepository _sessionRepository;

    /// <summary>Creates the handler.</summary>
    /// <param name="sessionRepository">Sessions and their lost-ticket document rows.</param>
    public GetSessionHistoryQueryHandler(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    /// <summary>
    /// Executes the paginated session history query with optional sorting and lost-ticket flags.
    /// </summary>
    /// <param name="request">The session history query parameters.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The paginated list of session history DTOs.</returns>
    public async Task<PagedSessionHistoryDto> Handle(GetSessionHistoryQuery request, CancellationToken cancellationToken)
    {
        var safePage = request.Page < 1 ? 1 : request.Page;
        var safePageSize = Math.Clamp(request.PageSize, 1, 50);

        var (items, totalCount) = string.IsNullOrWhiteSpace(request.SortBy)
            ? await _sessionRepository.GetHistoryPagedAsync(
                request.Search,
                request.Status,
                request.ParkingLotId,
                safePage,
                safePageSize,
                cancellationToken)
            : await _sessionRepository.GetHistoryPagedAsync(
                request.Search,
                request.Status,
                request.ParkingLotId,
                safePage,
                safePageSize,
                request.SortBy,
                request.SortDir,
                cancellationToken);

        // One extra query for the whole page instead of a lookup per row.
        var withLostTicket = await _sessionRepository.GetSessionIdsWithLostTicketAsync(
            items.Select(x => x.Id).ToList(),
            cancellationToken);

        var dtos = items.Select(x => SessionHistoryItemDto.From(x, withLostTicket?.Contains(x.Id) == true)).ToList();
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling((double)totalCount / safePageSize);

        return new PagedSessionHistoryDto(
            Items: dtos,
            TotalCount: totalCount,
            Page: safePage,
            PageSize: safePageSize,
            TotalPages: Math.Max(1, totalPages));
    }
}
