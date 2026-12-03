using MediatR;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Preferences;

/// <summary>
/// The caller's channel choices (defaults when never saved).
/// </summary>
/// <param name="UserId">Caller user identifier.</param>
public record GetPreferencesQuery(Guid UserId) : IRequest<NotificationPreferencesDto>;

/// <summary>
/// Saves the caller's channel choices.
/// </summary>
/// <param name="UserId">Caller user identifier.</param>
/// <param name="EmailEnabled">Whether email notifications are enabled.</param>
/// <param name="PushEnabled">Optional push toggle; null preserves the existing value on update or defaults to true on create.</param>
public record UpdatePreferencesCommand(Guid UserId, bool EmailEnabled, bool? PushEnabled = null) : IRequest<NotificationPreferencesDto>;

/// <summary>
/// Handles <see cref="GetPreferencesQuery"/> and <see cref="UpdatePreferencesCommand"/>.
/// </summary>
public class PreferenceHandlers :
    IRequestHandler<GetPreferencesQuery, NotificationPreferencesDto>,
    IRequestHandler<UpdatePreferencesCommand, NotificationPreferencesDto>
{
    private readonly INotificationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the handlers.
    /// </summary>
    /// <param name="repository">Notification store.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="clock">Clock.</param>
    public PreferenceHandlers(INotificationRepository repository, IUnitOfWork unitOfWork, TimeProvider clock)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    /// <summary>
    /// Reads the preference; no row means email and push are both on.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The preferences.</returns>
    public async Task<NotificationPreferencesDto> Handle(GetPreferencesQuery request, CancellationToken cancellationToken)
    {
        var preference = await _repository.GetPreferenceAsync(request.UserId, cancellationToken);
        return new NotificationPreferencesDto(preference?.EmailEnabled ?? true, preference?.PushEnabled ?? true);
    }

    /// <summary>
    /// Creates or updates the preference row.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The saved preferences.</returns>
    public async Task<NotificationPreferencesDto> Handle(UpdatePreferencesCommand request, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var preference = await _repository.GetPreferenceAsync(request.UserId, cancellationToken);
        if (preference == null)
        {
            var pushEnabled = request.PushEnabled ?? true;
            _repository.AddPreference(NotificationPreference.Create(request.UserId, request.EmailEnabled, now, pushEnabled));
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return new NotificationPreferencesDto(request.EmailEnabled, pushEnabled);
        }

        preference.Update(request.EmailEnabled, now, request.PushEnabled);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return new NotificationPreferencesDto(preference.EmailEnabled, preference.PushEnabled);
    }
}
