using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Session.Infrastructure.GrpcClients;

/// <summary>Notification Service's <c>Send</c> over gRPC (port 5109). Never throws, never retries.</summary>
public class NotificationGrpcSender : INotificationSender
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(2);

    private readonly NotificationGrpc.NotificationGrpcClient _client;
    private readonly ILogger<NotificationGrpcSender> _logger;

    /// <summary>Creates the sender.</summary>
    /// <param name="client">Notification gRPC client.</param>
    /// <param name="logger">Logger.</param>
    public NotificationGrpcSender(NotificationGrpc.NotificationGrpcClient client, ILogger<NotificationGrpcSender> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <summary>Sends the notification; any failure is logged by dedup key only.</summary>
    /// <param name="message">The notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken) =>
        TrySendAsync(message, cancellationToken);

    /// <summary>
    /// Attempts to send the notification via Notification Service gRPC and reports whether delivery succeeded.
    /// Never throws; transient failures are logged and return <c>false</c>.
    /// </summary>
    /// <param name="message">The notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if accepted; <c>false</c> on error.</returns>
    public async Task<bool> TrySendAsync(NotificationMessage message, CancellationToken cancellationToken)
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
                Priority = string.IsNullOrWhiteSpace(message.Priority) ? "Normal" : message.Priority
            }, deadline: DateTime.UtcNow.Add(CallTimeout), cancellationToken: cancellationToken);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Notification {DedupKey} not delivered: {ErrorType}", message.DedupKey, ex.GetType().Name);
            return false;
        }
    }
}
