namespace SmartParking.Shared.Contracts.Events.Notification;

/// <summary>
/// Asks Notification Service to store and deliver one user notification. Same fields as the gRPC Send call;
/// <paramref name="DedupKey"/> makes redelivery harmless.
/// </summary>
public record SendNotificationRequested(
    Guid UserId,
    string Category,
    string Title,
    string Body,
    string? LinkUrl,
    string? ReferenceId,
    string DedupKey,
    bool SendEmail);
