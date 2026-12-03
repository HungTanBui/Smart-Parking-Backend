using MediatR;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Notifications.Queries.GetNotifications;

/// <summary>
/// One page of the caller's notifications, newest first.
/// </summary>
public record GetNotificationsQuery(Guid UserId, bool UnreadOnly, int Page, int PageSize) : IRequest<PagedNotificationsDto>;

/// <summary>
/// Handles <see cref="GetNotificationsQuery"/>.
/// </summary>
public class GetNotificationsQueryHandler : IRequestHandler<GetNotificationsQuery, PagedNotificationsDto>
{
    /// <summary>Largest page the server returns.</summary>
    public const int MaxPageSize = 50;

    /// <summary>Largest page number accepted; beyond it (page - 1) * pageSize would overflow int.</summary>
    public const int MaxPage = int.MaxValue / MaxPageSize;

    private readonly INotificationRepository _repository;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="repository">Notification store.</param>
    public GetNotificationsQueryHandler(INotificationRepository repository) => _repository = repository;

    /// <summary>
    /// Clamps paging and reads the page.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The page.</returns>
    public async Task<PagedNotificationsDto> Handle(GetNotificationsQuery request, CancellationToken cancellationToken)
    {
        // Upper bound keeps (page - 1) * pageSize inside int; a huge page overflowed Skip into a 500
        var page = Math.Clamp(request.Page, 1, MaxPage);
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var (items, total) = await _repository.GetPageAsync(request.UserId, request.UnreadOnly, page, pageSize, cancellationToken);
        return new PagedNotificationsDto(items.Select(NotificationDto.From).ToList(), total, page, pageSize);
    }
}
