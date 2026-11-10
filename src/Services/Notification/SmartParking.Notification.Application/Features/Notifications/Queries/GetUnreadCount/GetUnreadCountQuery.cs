using MediatR;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Notifications.Queries.GetUnreadCount;

/// <summary>
/// How many of the caller's notifications are unread.
/// </summary>
public record GetUnreadCountQuery(Guid UserId) : IRequest<UnreadCountDto>;

/// <summary>
/// Handles <see cref="GetUnreadCountQuery"/>.
/// </summary>
public class GetUnreadCountQueryHandler : IRequestHandler<GetUnreadCountQuery, UnreadCountDto>
{
    private readonly INotificationRepository _repository;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="repository">Notification store.</param>
    public GetUnreadCountQueryHandler(INotificationRepository repository) => _repository = repository;

    /// <summary>
    /// Counts unread notifications.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The count.</returns>
    public async Task<UnreadCountDto> Handle(GetUnreadCountQuery request, CancellationToken cancellationToken) =>
        new(await _repository.CountUnreadAsync(request.UserId, cancellationToken));
}
