using FluentValidation;
using Grpc.Core;
using MediatR;
using SmartParking.Notification.Application.Features.Notifications.Commands.SendNotification;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Notification.API.Grpc;

/// <summary>
/// Internal gRPC entry point (port 5109 only) used by Parking and Session.
/// </summary>
public class NotificationGrpcService : NotificationGrpc.NotificationGrpcBase
{
    private readonly ISender _sender;

    /// <summary>
    /// Creates the service.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    public NotificationGrpcService(ISender sender) => _sender = sender;

    /// <summary>
    /// Stores and delivers one notification; a repeated dedup key returns the first one with created=false.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="context">Call context.</param>
    /// <returns>The notification id and whether it was new.</returns>
    public override async Task<SendNotificationResponse> Send(SendNotificationRequest request, ServerCallContext context)
    {
        try
        {
            var result = await _sender.Send(new SendNotificationCommand(
                request.UserId,
                request.Category,
                request.Title,
                request.Body,
                string.IsNullOrWhiteSpace(request.LinkUrl) ? null : request.LinkUrl,
                string.IsNullOrWhiteSpace(request.ReferenceId) ? null : request.ReferenceId,
                request.DedupKey,
                request.SendEmail), context.CancellationToken);

            return new SendNotificationResponse { NotificationId = result.NotificationId.ToString(), Created = result.Created };
        }
        catch (ValidationException ex)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, string.Join("; ", ex.Errors.Select(e => e.ErrorMessage))));
        }
    }
}
