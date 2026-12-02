using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Best-effort gRPC client that forwards Payment notifications to the Notification microservice.
/// </summary>
public sealed class NotificationGrpcSender : INotificationSender
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);
    private readonly NotificationGrpc.NotificationGrpcClient _client;
    private readonly ILogger<NotificationGrpcSender> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="NotificationGrpcSender"/>.
    /// </summary>
    /// <param name="client">Generated Notification gRPC client.</param>
    /// <param name="logger">Logger instance.</param>
    public NotificationGrpcSender(
        NotificationGrpc.NotificationGrpcClient client,
        ILogger<NotificationGrpcSender> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task SendAsync(PaymentNotificationMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.UserId == Guid.Empty)
        {
            return;
        }

        try
        {
            var request = new SendNotificationRequest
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
            };

            await _client.SendAsync(
                request,
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "Failed to send notification via gRPC for UserId {UserId}, DedupKey {DedupKey}.",
                message.UserId,
                message.DedupKey);
        }
    }
}
