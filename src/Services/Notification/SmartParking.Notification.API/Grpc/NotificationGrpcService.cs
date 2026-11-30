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
    /// <summary>Port of the gRPC endpoint when Kestrel:Endpoints:gRpc:Url is not set.</summary>
    public const int DefaultGrpcPort = 5109;

    private readonly ISender _sender;
    private readonly int _grpcPort;

    /// <summary>
    /// Creates the service.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="configuration">Configuration (Kestrel:Endpoints:gRpc:Url).</param>
    public NotificationGrpcService(ISender sender, IConfiguration configuration)
    {
        _sender = sender;
        _grpcPort = GrpcPort(configuration);
    }

    /// <summary>
    /// The port the gRPC endpoint listens on, from Kestrel:Endpoints:gRpc:Url.
    /// </summary>
    /// <param name="configuration">Configuration.</param>
    /// <returns>The port.</returns>
    public static int GrpcPort(IConfiguration configuration)
    {
        var url = configuration["Kestrel:Endpoints:gRpc:Url"];
        return string.IsNullOrWhiteSpace(url) ? DefaultGrpcPort : BindingAddress.Parse(url).Port;
    }

    /// <summary>
    /// Stores and delivers one notification; a repeated dedup key returns the first one with created=false.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="context">Call context.</param>
    /// <returns>The notification id and whether it was new.</returns>
    public override async Task<SendNotificationResponse> Send(SendNotificationRequest request, ServerCallContext context)
    {
        // RequireHost only matches the Host header, which a caller on the public REST port can forge; the socket port cannot be.
        if (context.GetHttpContext().Connection.LocalPort != _grpcPort)
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Internal endpoint."));
        }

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
                request.SendEmail,
                request.SendPush,
                string.IsNullOrWhiteSpace(request.Priority) ? null : request.Priority), context.CancellationToken);

            return new SendNotificationResponse { NotificationId = result.NotificationId.ToString(), Created = result.Created };
        }
        catch (ValidationException ex)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, string.Join("; ", ex.Errors.Select(e => e.ErrorMessage))));
        }
    }
}
