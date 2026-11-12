using Grpc.Core;
using MediatR;
using SmartParking.Shared.Grpc.Vehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleForGrpc;

namespace SmartParking.Vehicle.API.Grpc;

public class VehicleGrpcService : VehicleGrpc.VehicleGrpcBase
{
    private readonly ISender _sender;
    private readonly ILogger<VehicleGrpcService> _logger;

    public VehicleGrpcService(
        ISender sender,
        ILogger<VehicleGrpcService> logger)
    {
        _sender = sender;
        _logger = logger;
    }

    public override async Task<GetVehicleByIdResponse> GetVehicleById(
        GetVehicleByIdRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation("gRPC GetVehicleById called for: {VehicleId}", request.VehicleId);

        var vehicle = await _sender.Send(new GetVehicleForGrpcByIdQuery(request.VehicleId), context.CancellationToken);
        if (vehicle == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Vehicle '{request.VehicleId}' not found."));
        }

        return MapToProto(vehicle);
    }

    public override async Task<GetVehicleByIdResponse> GetVehicleByPlate(
        GetVehicleByPlateRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation("gRPC GetVehicleByPlate called for: {Plate}", request.LicensePlate);

        var vehicle = await _sender.Send(new GetVehicleForGrpcByPlateQuery(request.LicensePlate), context.CancellationToken);
        if (vehicle == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Vehicle with plate '{request.LicensePlate}' not found."));
        }

        return MapToProto(vehicle);
    }

    public override async Task<ValidateVehicleOwnershipResponse> ValidateVehicleOwnership(
        ValidateVehicleOwnershipRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation("gRPC ValidateVehicleOwnership called for Vehicle: {VehicleId}, User: {UserId}",
            request.VehicleId, request.UserId);

        var result = await _sender.Send(
            new ValidateVehicleOwnershipQuery(request.VehicleId, request.UserId),
            context.CancellationToken);

        return new ValidateVehicleOwnershipResponse
        {
            IsOwner = result.IsOwner,
            Message = result.Message
        };
    }

    private static GetVehicleByIdResponse MapToProto(VehicleGrpcDto vehicle) => new()
    {
        VehicleId = vehicle.VehicleCode,
        OwnerUserId = vehicle.OwnerUserId.ToString(),
        LicensePlate = vehicle.LicensePlate,
        Brand = vehicle.Brand,
        Model = vehicle.Model,
        VehicleType = vehicle.VehicleType,
        IsActive = vehicle.IsActive
    };
}
