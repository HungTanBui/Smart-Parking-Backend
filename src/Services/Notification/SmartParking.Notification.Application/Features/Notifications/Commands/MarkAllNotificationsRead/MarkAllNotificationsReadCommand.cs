using MediatR;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Notifications.Commands.MarkAllNotificationsRead;

/// <summary>
/// Marks all of the caller's notifications read.
/// </summary>
public record MarkAllNotificationsReadCommand(Guid UserId) : IRequest;

/// <summary>
/// Handles <see cref="MarkAllNotificationsReadCommand"/>.
/// </summary>
public class MarkAllNotificationsReadCommandHandler : IRequestHandler<MarkAllNotificationsReadCommand>
{
    private readonly INotificationRepository _repository;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="repository">Notification store.</param>
    /// <param name="clock">Clock.</param>
    public MarkAllNotificationsReadCommandHandler(INotificationRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    /// <summary>
    /// Updates only the caller's unread rows.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task Handle(MarkAllNotificationsReadCommand request, CancellationToken cancellationToken)
    {
        await _repository.MarkAllReadAsync(request.UserId, _clock.GetUtcNow().UtcDateTime, cancellationToken);
    }
}
