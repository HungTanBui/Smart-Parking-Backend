using Grpc.Core;
using MediatR;
using SmartParking.Shared.Grpc.Workforce;
using SmartParking.Workforce.Application.Features.Shifts;

namespace SmartParking.Workforce.API.Grpc;

/// <summary>
/// Internal gRPC endpoints of the Workforce service (called by Parking).
/// </summary>
public sealed class WorkforceGrpcService : WorkforceGrpc.WorkforceGrpcBase
{
    private readonly ISender _sender;

    /// <summary>
    /// Creates the service.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    public WorkforceGrpcService(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Removes the unstarted shifts of a staff member at a lot they were taken off.
    /// </summary>
    /// <param name="request">Staff and lot ids.</param>
    /// <param name="context">The gRPC call context.</param>
    /// <returns>How many shifts were removed.</returns>
    public override async Task<ReleaseStaffFromLotResponse> ReleaseStaffFromLot(
        ReleaseStaffFromLotRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.StaffUserId, out var staffId) || !Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "staff_user_id and parking_lot_id must be GUIDs."));
        }

        var removed = await _sender.Send(new ReleaseStaffFromLotCommand(staffId, lotId), context.CancellationToken);
        return new ReleaseStaffFromLotResponse { RemovedShifts = removed };
    }

    /// <summary>
    /// Whether the staff member is on shift at the lot now (lots without a roster today allow everyone assigned).
    /// </summary>
    /// <param name="request">Staff and lot ids.</param>
    /// <param name="context">The gRPC call context.</param>
    /// <returns>Whether the staff member is on shift.</returns>
    public override async Task<IsStaffOnShiftResponse> IsStaffOnShift(IsStaffOnShiftRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.StaffUserId, out var staffId) || !Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "staff_user_id and parking_lot_id must be GUIDs."));
        }

        var onShift = await _sender.Send(new IsStaffOnShiftQuery(staffId, lotId), context.CancellationToken);
        return new IsStaffOnShiftResponse { OnShift = onShift };
    }
}
