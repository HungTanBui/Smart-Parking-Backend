using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Notifications.Commands.SendNotification;

/// <summary>
/// Internal request (gRPC) to store, push and optionally email/external-push one notification.
/// </summary>
/// <param name="UserId">Recipient user identifier string.</param>
/// <param name="Category">Notification category.</param>
/// <param name="Title">Short notification title.</param>
/// <param name="Body">Notification body text.</param>
/// <param name="LinkUrl">Optional relative link path.</param>
/// <param name="ReferenceId">Optional source record identifier.</param>
/// <param name="DedupKey">Deduplication key unique per user.</param>
/// <param name="SendEmail">Whether to queue an email notification.</param>
/// <param name="SendPush">Whether to queue an external push notification.</param>
/// <param name="Priority">Optional priority ("Normal" or "High"; null/empty defaults to Normal).</param>
public record SendNotificationCommand(
    string UserId,
    string Category,
    string Title,
    string Body,
    string? LinkUrl,
    string? ReferenceId,
    string DedupKey,
    bool SendEmail,
    bool SendPush = false,
    string? Priority = null) : IRequest<SendNotificationResult>;

/// <summary>
/// Shape checks for <see cref="SendNotificationCommand"/>.
/// </summary>
public class SendNotificationCommandValidator : AbstractValidator<SendNotificationCommand>
{
    /// <summary>
    /// Defines the rules.
    /// </summary>
    public SendNotificationCommandValidator()
    {
        RuleFor(x => x.UserId)
            .Must(id => Guid.TryParse(id, out var g) && g != Guid.Empty)
            .WithMessage("userId phải là Guid hợp lệ.");
        RuleFor(x => x.Category)
            .Must(BeKnownCategory)
            .WithMessage("category phải là Booking, Payment, Session hoặc Shift.");
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Body).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.DedupKey).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ReferenceId).MaximumLength(100);
        RuleFor(x => x.LinkUrl)
            .MaximumLength(500)
            .Must(IsSafeRelativeLink)
            .WithMessage("linkUrl phải là đường dẫn tương đối bắt đầu bằng '/'.");
    }

    /// <summary>
    /// Accepts only enum names, not numbers (Enum.TryParse would take "7").
    /// </summary>
    /// <param name="category">Raw category.</param>
    /// <returns>True when it names a category.</returns>
    public static bool BeKnownCategory(string? category) =>
        category != null && Enum.GetNames<NotificationCategory>().Contains(category, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Allows an in-app path only: "/x" yes; "//host", "/\host", absolute URLs and javascript: no.
    /// </summary>
    /// <param name="link">Raw link, may be null.</param>
    /// <returns>True when empty or a safe relative path.</returns>
    public static bool IsSafeRelativeLink(string? link) =>
        string.IsNullOrEmpty(link) ||
        (link.StartsWith('/') &&
         !link.StartsWith("//", StringComparison.Ordinal) &&
         !link.Contains('\\') &&
         Uri.IsWellFormedUriString(link, UriKind.Relative));
}

/// <summary>
/// Stores the notification once per (user, dedup key), pushes it to the hub and queues email/external push when wanted.
/// </summary>
public class SendNotificationCommandHandler : IRequestHandler<SendNotificationCommand, SendNotificationResult>
{
    private readonly INotificationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationPusher _pusher;
    private readonly INotificationEmailQueue _emailQueue;
    private readonly INotificationPushQueue? _pushQueue;
    private readonly TimeProvider _clock;
    private readonly ILogger<SendNotificationCommandHandler> _logger;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="repository">Notification store.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="pusher">Realtime pusher.</param>
    /// <param name="emailQueue">Background email queue.</param>
    /// <param name="clock">Clock.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="pushQueue">Optional background external push queue.</param>
    public SendNotificationCommandHandler(
        INotificationRepository repository,
        IUnitOfWork unitOfWork,
        INotificationPusher pusher,
        INotificationEmailQueue emailQueue,
        TimeProvider clock,
        ILogger<SendNotificationCommandHandler> logger,
        INotificationPushQueue? pushQueue = null)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _pusher = pusher;
        _emailQueue = emailQueue;
        _clock = clock;
        _logger = logger;
        _pushQueue = pushQueue;
    }

    /// <summary>
    /// Handles the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The notification id and whether it was new.</returns>
    public async Task<SendNotificationResult> Handle(SendNotificationCommand request, CancellationToken cancellationToken)
    {
        // Callers may send upper case or braces; SignalR matches user ids by exact string, so use the JWT "D" form.
        var userId = Guid.Parse(request.UserId);

        var existing = await _repository.GetByDedupKeyAsync(userId, request.DedupKey, cancellationToken);
        if (existing != null)
        {
            return new SendNotificationResult(existing.Id, false);
        }

        var priority = string.Equals(request.Priority, nameof(NotificationPriority.High), StringComparison.OrdinalIgnoreCase)
            ? NotificationPriority.High
            : NotificationPriority.Normal;

        NotificationPreference? preference = null;
        if (request.SendEmail || request.SendPush)
        {
            preference = await _repository.GetPreferenceAsync(userId, cancellationToken);
        }

        var emailStatus = EmailDeliveryStatus.NotRequested;
        if (request.SendEmail)
        {
            emailStatus = preference is { EmailEnabled: false } ? EmailDeliveryStatus.Disabled : EmailDeliveryStatus.Pending;
        }

        var pushStatus = PushDeliveryStatus.NotRequested;
        if (request.SendPush)
        {
            pushStatus = preference is { PushEnabled: false } && priority != NotificationPriority.High
                ? PushDeliveryStatus.Disabled
                : PushDeliveryStatus.Pending;
        }

        var notification = UserNotification.Create(
            userId,
            Enum.Parse<NotificationCategory>(request.Category, ignoreCase: true),
            request.Title.Trim(),
            request.Body.Trim(),
            string.IsNullOrWhiteSpace(request.LinkUrl) ? null : request.LinkUrl,
            string.IsNullOrWhiteSpace(request.ReferenceId) ? null : request.ReferenceId,
            request.DedupKey,
            emailStatus,
            _clock.GetUtcNow().UtcDateTime,
            pushStatus,
            priority);

        if (!await _repository.TryInsertAsync(notification, cancellationToken))
        {
            // Lost a race with an identical Send; the other call already pushed it.
            var winner = await _repository.GetByDedupKeyAsync(userId, request.DedupKey, cancellationToken);
            return new SendNotificationResult(winner?.Id ?? Guid.Empty, false);
        }

        try
        {
            await _pusher.PushAsync(userId.ToString(), NotificationDto.From(notification), cancellationToken);
        }
        catch (Exception ex)
        {
            // Stored already; the user still sees it in the list, so a failed push must not fail the call.
            _logger.LogWarning(ex, "Realtime push failed for notification {NotificationId}", notification.Id);
        }

        var statusUpdated = false;
        if (emailStatus == EmailDeliveryStatus.Pending && !_emailQueue.TryEnqueue(notification.Id))
        {
            _logger.LogWarning("Email queue full; notification {NotificationId} email marked failed", notification.Id);
            notification.SetEmailStatus(EmailDeliveryStatus.Failed);
            statusUpdated = true;
        }

        if (pushStatus == PushDeliveryStatus.Pending && _pushQueue is not null && !_pushQueue.TryEnqueue(notification.Id))
        {
            _logger.LogWarning("Push queue full; notification {NotificationId} push marked failed", notification.Id);
            notification.SetPushStatus(PushDeliveryStatus.Failed);
            statusUpdated = true;
        }

        if (statusUpdated)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new SendNotificationResult(notification.Id, true);
    }
}
