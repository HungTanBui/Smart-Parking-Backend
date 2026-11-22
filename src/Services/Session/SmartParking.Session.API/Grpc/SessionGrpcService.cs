using Grpc.Core;
using MediatR;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByUser;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionForGrpc;
using SmartParking.Shared.Grpc.Session;

namespace SmartParking.Session.API.Grpc;

/// <summary>
/// gRPC service exposing parking session queries for other internal microservices.
/// </summary>
public class SessionGrpcService : SessionGrpc.SessionGrpcBase
{
    private readonly ISender _sender;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionGrpcService"/> class.
    /// </summary>
    /// <param name="sender">The MediatR sender.</param>
    public SessionGrpcService(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Retrieves parking session details by session ID via gRPC.
    /// </summary>
    /// <param name="request">The gRPC request containing SessionId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A <see cref="GetSessionByIdResponse"/> with session details.</returns>
    public override async Task<GetSessionByIdResponse> GetSessionById(
        GetSessionByIdRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.SessionId, out var sessionId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid session ID."));
        }

        var session = await _sender.Send(new GetSessionForGrpcQuery(sessionId), context.CancellationToken)
            ?? throw new RpcException(new Status(StatusCode.NotFound, "Parking session not found."));

        return MapToProto(session);
    }

    /// <summary>
    /// Retrieves the most recent active booking/session for a specific user via gRPC; NotFound when none is active.
    /// </summary>
    /// <param name="request">The gRPC request containing UserId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A <see cref="GetSessionByIdResponse"/> with active session details.</returns>
    public override async Task<GetSessionByIdResponse> GetActiveSessionByUser(
        GetActiveSessionByUserRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid user ID."));
        }

        var active = await _sender.Send(new GetActiveSessionByUserQuery(userId), context.CancellationToken)
            ?? throw new RpcException(new Status(StatusCode.NotFound, "No active parking session found for user."));

        return MapToProto(active);
    }

    /// <summary>
    /// Checks whether an active parking session exists for the given license plate.
    /// </summary>
    public override async Task<HasActiveSessionByPlateResponse> HasActiveSessionByPlate(
        HasActiveSessionByPlateRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.PlateNumber))
        {
            return new HasActiveSessionByPlateResponse { HasActiveSession = false };
        }

        var hasActive = await _sender.Send(new HasActiveSessionByPlateQuery(request.PlateNumber), context.CancellationToken);
        var reservationId = hasActive
            ? await _sender.Send(new GetActiveSessionReservationByPlateQuery(request.PlateNumber), context.CancellationToken)
            : null;
        return new HasActiveSessionByPlateResponse
        {
            HasActiveSession = hasActive,
            ReservationId = reservationId?.ToString() ?? string.Empty
        };
    }

    /// <summary>
    /// Maps a <see cref="SessionGrpcDto"/> to its gRPC proto response.
    /// </summary>
    /// <param name="session">The parking session DTO.</param>
    /// <returns>A mapped <see cref="GetSessionByIdResponse"/>.</returns>
    private static GetSessionByIdResponse MapToProto(SessionGrpcDto session) =>
        new()
        {
            SessionId = session.SessionId.ToString(),
            UserId = session.OwnerUserId?.ToString() ?? string.Empty,
            ParkingLotId = session.ParkingLotId.ToString(),
            SlotId = session.SlotCode,
            VehicleId = session.VehicleIdentifier,
            Status = session.Status,
            CheckInTime = session.EntryTimeUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            CheckOutTime = session.ExitTimeUtc.HasValue ? session.ExitTimeUtc.Value.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") : string.Empty,
            Fee = session.TotalFeeVnd
        };

    /// <summary>
    /// Returns all distinct session IDs and vehicle/entry metadata belonging to a parking lot for payment revenue attribution.
    /// </summary>
    /// <param name="request">Lot identifier request.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>Session IDs and enriched metadata associated with the parking lot.</returns>
    public override async Task<GetLotSessionIdsResponse> GetLotSessionIds(
        GetLotSessionIdsRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            return new GetLotSessionIdsResponse();
        }

        var items = await _sender.Send(new GetLotSessionIdsForGrpcQuery(lotId), context.CancellationToken);
        var response = new GetLotSessionIdsResponse();
        foreach (var item in items)
        {
            response.SessionIds.Add(item.SessionId);
            response.Items.Add(new LotSessionDetail
            {
                SessionId = item.SessionId,
                LicensePlate = item.LicensePlate,
                VehicleType = item.VehicleType,
                BodyType = item.BodyType,
                EntryAutoAccepted = item.EntryAutoAccepted,
                HasReservation = item.HasReservation
            });
        }

        return response;
    }
}
