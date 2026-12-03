using Grpc.Core;
using MediatR;
using SmartParking.Shared.Grpc.Vehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.SyncVneidVehicles;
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

    public override async Task<SyncVneidVehiclesResponse> SyncVneidVehicles(
        SyncVneidVehiclesRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "user_id must be a GUID."));
        }

        var results = await _sender.Send(new SyncVneidVehiclesCommand(userId, request.Vehicles
            .Select(v => new VneidVehicleInput(v.LicensePlate, v.VehicleType, v.EngineType, v.Brand, v.Model, v.Color))
            .ToList()), context.CancellationToken);

        var response = new SyncVneidVehiclesResponse();
        response.Results.AddRange(results.Select(r => new VneidVehicleSyncItem
        {
            LicensePlate = r.LicensePlate,
            Outcome = r.Outcome.ToString()
        }));
        return response;
    }

    /// <summary>
    /// Maps a <see cref="VehicleGrpcDto"/> to the protobuf <see cref="GetVehicleByIdResponse"/> message.
    /// </summary>
    /// <param name="vehicle">Internal vehicle gRPC DTO.</param>
    /// <returns>Protobuf response containing vehicle metadata, normalized engine type, and active Auto-pay consent.</returns>
    private static GetVehicleByIdResponse MapToProto(VehicleGrpcDto vehicle) => new()
    {
        VehicleId = vehicle.VehicleCode,
        OwnerUserId = vehicle.OwnerUserId.ToString(),
        LicensePlate = vehicle.LicensePlate,
        Brand = vehicle.Brand,
        Model = vehicle.Model,
        VehicleType = vehicle.VehicleType,
        IsActive = vehicle.IsActive,
        EngineType = vehicle.EngineType,
        AutoPayment = vehicle.IsActive && vehicle.AutoPayment
    };
}
