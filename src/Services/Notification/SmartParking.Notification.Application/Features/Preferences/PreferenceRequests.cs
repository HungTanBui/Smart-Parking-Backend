using MediatR;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Preferences;

/// <summary>
/// The caller's channel choices (defaults when never saved).
/// </summary>
public record GetPreferencesQuery(Guid UserId) : IRequest<NotificationPreferencesDto>;

/// <summary>
/// Saves the caller's channel choices.
/// </summary>
public record UpdatePreferencesCommand(Guid UserId, bool EmailEnabled) : IRequest<NotificationPreferencesDto>;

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
    /// Reads the preference; no row means email on.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The preferences.</returns>
    public async Task<NotificationPreferencesDto> Handle(GetPreferencesQuery request, CancellationToken cancellationToken)
    {
        var preference = await _repository.GetPreferenceAsync(request.UserId, cancellationToken);
        return new NotificationPreferencesDto(preference?.EmailEnabled ?? true);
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
            _repository.AddPreference(NotificationPreference.Create(request.UserId, request.EmailEnabled, now));
        }
        else
        {
            preference.Update(request.EmailEnabled, now);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return new NotificationPreferencesDto(request.EmailEnabled);
    }
}
