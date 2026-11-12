using Grpc.Core;
using SmartParking.Shared.Grpc.Vehicle;
using SmartParking.Vehicle.Application.Helpers;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.API.Grpc;

public class VehicleGrpcService : VehicleGrpc.VehicleGrpcBase
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly IVehicleShareRepository _shareRepository;
    private readonly ILogger<VehicleGrpcService> _logger;

    public VehicleGrpcService(
        IVehicleRepository vehicleRepository,
        IVehicleShareRepository shareRepository,
        ILogger<VehicleGrpcService> logger)
    {
        _vehicleRepository = vehicleRepository;
        _shareRepository = shareRepository;
        _logger = logger;
    }

    public override async Task<GetVehicleByIdResponse> GetVehicleById(
        GetVehicleByIdRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation("gRPC GetVehicleById called for: {VehicleId}", request.VehicleId);

        var vehicle = await _vehicleRepository.GetByIdOrCodeAsync(request.VehicleId, context.CancellationToken);
        if (vehicle == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Vehicle '{request.VehicleId}' not found."));
        }

        return new GetVehicleByIdResponse
        {
            VehicleId = vehicle.VehicleCode,
            OwnerUserId = vehicle.UserId.ToString(),
            LicensePlate = vehicle.LicensePlate,
            Brand = vehicle.VehicleBrand ?? string.Empty,
            Model = vehicle.VehicleModel ?? string.Empty,
            VehicleType = vehicle.VehicleType.ToString(),
            IsActive = vehicle.IsActive
        };
    }

    public override async Task<GetVehicleByIdResponse> GetVehicleByPlate(
        GetVehicleByPlateRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation("gRPC GetVehicleByPlate called for: {Plate}", request.LicensePlate);

        var normalized = LicensePlateHelper.Normalize(request.LicensePlate);
        var vehicle = await _vehicleRepository.GetByNormalizedLicensePlateAsync(normalized, context.CancellationToken);
        if (vehicle == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Vehicle with plate '{request.LicensePlate}' not found."));
        }

        return new GetVehicleByIdResponse
        {
            VehicleId = vehicle.VehicleCode,
            OwnerUserId = vehicle.UserId.ToString(),
            LicensePlate = vehicle.LicensePlate,
            Brand = vehicle.VehicleBrand ?? string.Empty,
            Model = vehicle.VehicleModel ?? string.Empty,
            VehicleType = vehicle.VehicleType.ToString(),
            IsActive = vehicle.IsActive
        };
    }

    public override async Task<ValidateVehicleOwnershipResponse> ValidateVehicleOwnership(
        ValidateVehicleOwnershipRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation("gRPC ValidateVehicleOwnership called for Vehicle: {VehicleId}, User: {UserId}",
            request.VehicleId, request.UserId);

        var vehicle = await _vehicleRepository.GetByIdOrCodeAsync(request.VehicleId, context.CancellationToken);
        if (vehicle == null)
        {
            return new ValidateVehicleOwnershipResponse
            {
                IsOwner = false,
                Message = "Phương tiện không tồn tại trong hệ thống."
            };
        }

        if (!Guid.TryParse(request.UserId, out var expectedUserId))
        {
            return new ValidateVehicleOwnershipResponse
            {
                IsOwner = false,
                Message = "ID người dùng không hợp lệ."
            };
        }

        var isOwner = vehicle.UserId == expectedUserId;
        var isShared = !isOwner && await _shareRepository.HasActiveShareAsync(vehicle.Id, expectedUserId, context.CancellationToken);

        if (!isOwner && !isShared)
        {
            return new ValidateVehicleOwnershipResponse
            {
                IsOwner = false,
                Message = "Phương tiện này không thuộc quyền sở hữu hoặc chia sẻ của người dùng chỉ định."
            };
        }

        return new ValidateVehicleOwnershipResponse
        {
            IsOwner = true,
            Message = isOwner ? "Xác thực sở hữu phương tiện thành công." : "Xác thực quyền sử dụng xe được chia sẻ thành công."
        };
    }
}
