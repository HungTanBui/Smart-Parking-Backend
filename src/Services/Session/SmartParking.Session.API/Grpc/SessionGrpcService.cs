using Grpc.Core;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Session.API.Grpc;

public class SessionGrpcService : BookingGrpc.BookingGrpcBase
{
    private readonly IParkingSessionRepository _sessionRepository;

    public SessionGrpcService(IParkingSessionRepository sessionRepository)
    {
        _sessionRepository = sessionRepository;
    }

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

    public override async Task<GetBookingByIdResponse> GetActiveBookingByUser(
        GetActiveBookingByUserRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid user ID."));
        }

        var sessions = await _sessionRepository.GetByOwnerUserIdAsync(userId, context.CancellationToken);
        var active = sessions.FirstOrDefault(s => s.Status == Domain.Enums.ParkingSessionStatus.Active)
            ?? sessions.FirstOrDefault()
            ?? throw new RpcException(new Status(StatusCode.NotFound, "No active parking session found for user."));

        return MapToProto(active);
    }

    private static GetBookingByIdResponse MapToProto(Domain.Entities.ParkingSession session) =>
        new()
        {
            BookingId = session.Id.ToString(),
            UserId = session.OwnerUserId?.ToString() ?? string.Empty,
            ParkingLotId = session.ParkingLotId.ToString(),
            SlotId = session.SlotCode,
            VehicleId = session.RegisteredVehicleId ?? session.EntryLicensePlate,
            Status = session.Status.ToString(),
            CheckInTime = session.EntryTimeUtc.ToString("O"),
            CheckOutTime = session.ExitTimeUtc?.ToString("O") ?? string.Empty,
            Fee = session.TotalFeeVnd
        };
}
