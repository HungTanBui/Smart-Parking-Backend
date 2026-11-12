using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Infrastructure.Notifications;

/// <summary>
/// Best-effort sender delivering vehicle sharing notifications via Notification Service over gRPC.
/// Sends notifications across both Email and In-App channels (BR-VEH-03).
/// </summary>
public class VehicleNotificationSender : IVehicleNotificationSender
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);
    private readonly NotificationGrpc.NotificationGrpcClient _client;
    private readonly ILogger<VehicleNotificationSender> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="VehicleNotificationSender"/>.
    /// </summary>
    /// <param name="client">Notification gRPC client.</param>
    /// <param name="logger">Logger instance.</param>
    public VehicleNotificationSender(NotificationGrpc.NotificationGrpcClient client, ILogger<VehicleNotificationSender> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task SendVehicleShareGrantedNotificationAsync(
        Guid recipientUserId,
        string ownerName,
        string licensePlate,
        Guid shareId,
        CancellationToken ct = default)
    {
        var dedupKey = $"veh-share-granted:{shareId}:{DateTime.UtcNow:yyyyMMddHHmm}";
        try
        {
            await _client.SendAsync(new SendNotificationRequest
            {
                UserId = recipientUserId.ToString(),
                Category = "Vehicle",
                Title = "Bạn được chia sẻ quyền sử dụng phương tiện",
                Body = $"{ownerName} đã chia sẻ quyền sử dụng xe ({licensePlate}) cho bạn. Bạn có thể sử dụng xe này để ra/vào bãi đỗ xe tự động mở barie.",
                LinkUrl = "/vehicles",
                ReferenceId = shareId.ToString(),
                DedupKey = dedupKey,
                SendEmail = true
            }, deadline: DateTime.UtcNow.Add(CallTimeout), cancellationToken: ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Vehicle share notification {DedupKey} could not be delivered: {ErrorType}", dedupKey, ex.GetType().Name);
        }
    }

    /// <inheritdoc/>
    public async Task SendVehicleShareRevokedNotificationAsync(
        Guid recipientUserId,
        string ownerName,
        string licensePlate,
        Guid shareId,
        CancellationToken ct = default)
    {
        var dedupKey = $"veh-share-revoked:{shareId}:{DateTime.UtcNow:yyyyMMddHHmm}";
        try
        {
            await _client.SendAsync(new SendNotificationRequest
            {
                UserId = recipientUserId.ToString(),
                Category = "Vehicle",
                Title = "Quyền sử dụng phương tiện đã bị thu hồi",
                Body = $"{ownerName} đã thu hồi quyền sử dụng phương tiện ({licensePlate}) của bạn.",
                LinkUrl = "/vehicles",
                ReferenceId = shareId.ToString(),
                DedupKey = dedupKey,
                SendEmail = true
            }, deadline: DateTime.UtcNow.Add(CallTimeout), cancellationToken: ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Vehicle share revoke notification {DedupKey} could not be delivered: {ErrorType}", dedupKey, ex.GetType().Name);
        }
    }
}

