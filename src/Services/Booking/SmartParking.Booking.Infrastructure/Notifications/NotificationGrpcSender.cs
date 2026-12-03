using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Booking.Infrastructure.Notifications;

/// <summary>
/// Best-effort sender delivering user notifications via Notification Service over gRPC.
/// </summary>
public class NotificationGrpcSender : INotificationSender
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(2);

    private readonly NotificationGrpc.NotificationGrpcClient _client;
    private readonly ILogger<NotificationGrpcSender> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="NotificationGrpcSender"/>.
    /// </summary>
    /// <param name="client">The Notification gRPC client.</param>
    /// <param name="logger">Logger.</param>
    public NotificationGrpcSender(NotificationGrpc.NotificationGrpcClient client, ILogger<NotificationGrpcSender> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        _ = await TrySendAsync(message, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> TrySendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        try
        {
            await _client.SendAsync(new SendNotificationRequest
            {
                UserId = message.UserId.ToString(),
                Category = message.Category,
                Title = message.Title,
                Body = message.Body,
                LinkUrl = message.LinkUrl ?? string.Empty,
                ReferenceId = message.ReferenceId ?? string.Empty,
                DedupKey = message.DedupKey,
                SendEmail = message.SendEmail,
                SendPush = message.SendPush,
                Priority = message.Priority ?? string.Empty
            }, deadline: DateTime.UtcNow.Add(CallTimeout), cancellationToken: cancellationToken);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Notification {DedupKey} not delivered: {ErrorType}", message.DedupKey, ex.GetType().Name);
            return false;
        }
    }
}
