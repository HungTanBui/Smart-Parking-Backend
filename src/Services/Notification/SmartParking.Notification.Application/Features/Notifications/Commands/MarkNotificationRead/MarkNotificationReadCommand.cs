using MediatR;
using SmartParking.Notification.Application.Common;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Notifications.Commands.MarkNotificationRead;

/// <summary>
/// Marks one of the caller's notifications read.
/// </summary>
public record MarkNotificationReadCommand(Guid UserId, Guid NotificationId) : IRequest<NotificationDto>;

/// <summary>
/// Handles <see cref="MarkNotificationReadCommand"/>.
/// </summary>
public class MarkNotificationReadCommandHandler : IRequestHandler<MarkNotificationReadCommand, NotificationDto>
{
    private readonly INotificationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="repository">Notification store.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="clock">Clock.</param>
    public MarkNotificationReadCommandHandler(INotificationRepository repository, IUnitOfWork unitOfWork, TimeProvider clock)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    /// <summary>
    /// Marks it read; another user's id answers like a missing one so ids cannot be probed.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated notification.</returns>
    public async Task<NotificationDto> Handle(MarkNotificationReadCommand request, CancellationToken cancellationToken)
    {
        var notification = await _repository.GetForUserAsync(request.NotificationId, request.UserId, cancellationToken)
            ?? throw new NotFoundException();

        if (!notification.IsRead)
        {
            notification.MarkAsRead(_clock.GetUtcNow().UtcDateTime);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return NotificationDto.From(notification);
    }
}
