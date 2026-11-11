using Grpc.Core;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Session.API.Grpc;

/// <summary>
/// gRPC service exposing booking/session queries for other internal microservices.
/// </summary>
public class SessionGrpcService : BookingGrpc.BookingGrpcBase
{
    private readonly IParkingSessionRepository _sessionRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionGrpcService"/> class.
    /// </summary>
    /// <param name="sessionRepository">The parking session repository.</param>
    public SessionGrpcService(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

    /// <summary>
    /// Retrieves booking/session details by session ID via gRPC.
    /// </summary>
    /// <param name="request">The gRPC request containing BookingId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A <see cref="GetBookingByIdResponse"/> with session details.</returns>
    public override async Task<GetBookingByIdResponse> GetBookingById(
        GetBookingByIdRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.BookingId, out var sessionId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid session ID."));
        }

        var session = await _sessionRepository.GetByIdAsync(sessionId, context.CancellationToken)
            ?? throw new RpcException(new Status(StatusCode.NotFound, "Parking session not found."));

        return MapToProto(session);
    }

    /// <summary>
    /// Retrieves the most recent active booking/session for a specific user via gRPC; NotFound when none is active.
    /// </summary>
    /// <param name="request">The gRPC request containing UserId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A <see cref="GetBookingByIdResponse"/> with active session details.</returns>
    public override async Task<GetBookingByIdResponse> GetActiveBookingByUser(
        GetActiveBookingByUserRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid user ID."));
        }

        var sessions = await _sessionRepository.GetByOwnerUserIdAsync(userId, context.CancellationToken);
        // Only an open session counts: returning a finished one made callers think the user was still parked.
        var active = sessions.FirstOrDefault(s => s.Status == Domain.Enums.ParkingSessionStatus.Active)
            ?? throw new RpcException(new Status(StatusCode.NotFound, "No active parking session found for user."));

        return MapToProto(active);
    }

    /// <summary>
    /// Maps a <see cref="Domain.Entities.ParkingSession"/> entity to its gRPC proto response.
    /// </summary>
    /// <param name="session">The parking session entity.</param>
    /// <returns>A mapped <see cref="GetBookingByIdResponse"/>.</returns>
    private static GetBookingByIdResponse MapToProto(Domain.Entities.ParkingSession session) =>
        new()
        {
            BookingId = session.Id.ToString(),
            UserId = session.OwnerUserId?.ToString() ?? string.Empty,
            ParkingLotId = session.ParkingLotId.ToString(),
            SlotId = session.SlotCode,
            VehicleId = session.RegisteredVehicleId ?? session.EntryLicensePlate,
            Status = session.Status.ToString(),
            CheckInTime = session.EntryTimeUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            CheckOutTime = session.ExitTimeUtc.HasValue ? session.ExitTimeUtc.Value.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") : string.Empty,
            Fee = session.TotalFeeVnd
        };
}
