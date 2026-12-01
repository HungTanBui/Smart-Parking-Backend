using MediatR;
using SmartParking.Vehicle.Application.Helpers;
using SmartParking.Vehicle.Domain.Constants;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleForGrpc;

public sealed record VehicleGrpcDto(
    string VehicleCode,
    Guid OwnerUserId,
    string LicensePlate,
    string Brand,
    string Model,
    string VehicleType,
    bool IsActive,
    string EngineType = EngineTypes.GasOil,
    bool AutoPayment = false)
{
    /// <summary>
    /// Creates a <see cref="VehicleGrpcDto"/> from a domain <see cref="Domain.Entities.Vehicle"/> entity.
    /// </summary>
    /// <param name="v">The vehicle entity.</param>
    /// <returns>The mapped gRPC vehicle DTO with normalized engine type and Auto-pay consent.</returns>
    public static VehicleGrpcDto FromEntity(Domain.Entities.Vehicle v) => new(
        v.VehicleCode,
        v.UserId,
        v.LicensePlate,
        v.VehicleBrand ?? string.Empty,
        v.VehicleModel ?? string.Empty,
        v.VehicleType.ToString(),
        v.IsActive,
        EngineTypes.Normalize(v.EngineType),
        v.AutoPayment);
}

public sealed record GetVehicleForGrpcByIdQuery(string VehicleId) : IRequest<VehicleGrpcDto?>;

public sealed record GetVehicleForGrpcByPlateQuery(string LicensePlate) : IRequest<VehicleGrpcDto?>;

public sealed record ValidateVehicleOwnershipQuery(string VehicleId, string UserId) : IRequest<VehicleOwnershipResult>;

public sealed record VehicleOwnershipResult(bool IsOwner, string Message);

public sealed class GetVehicleForGrpcByIdHandler : IRequestHandler<GetVehicleForGrpcByIdQuery, VehicleGrpcDto?>
{
    private readonly IVehicleRepository _vehicleRepository;

    public GetVehicleForGrpcByIdHandler(IVehicleRepository vehicleRepository)
    {
        _vehicleRepository = vehicleRepository;
    }

    public async Task<VehicleGrpcDto?> Handle(GetVehicleForGrpcByIdQuery request, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleRepository.GetByIdOrCodeAsync(request.VehicleId, cancellationToken);
        return vehicle == null ? null : VehicleGrpcDto.FromEntity(vehicle);
    }
}

public sealed class GetVehicleForGrpcByPlateHandler : IRequestHandler<GetVehicleForGrpcByPlateQuery, VehicleGrpcDto?>
{
    private readonly IVehicleRepository _vehicleRepository;

    public GetVehicleForGrpcByPlateHandler(IVehicleRepository vehicleRepository)
    {
        _vehicleRepository = vehicleRepository;
    }

    public async Task<VehicleGrpcDto?> Handle(GetVehicleForGrpcByPlateQuery request, CancellationToken cancellationToken)
    {
        var normalized = LicensePlateHelper.Normalize(request.LicensePlate);
        var vehicle = await _vehicleRepository.GetByNormalizedLicensePlateAsync(normalized, cancellationToken);
        return vehicle == null ? null : VehicleGrpcDto.FromEntity(vehicle);
    }
}

public sealed class ValidateVehicleOwnershipHandler : IRequestHandler<ValidateVehicleOwnershipQuery, VehicleOwnershipResult>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly IVehicleShareRepository _shareRepository;

    public ValidateVehicleOwnershipHandler(
        IVehicleRepository vehicleRepository,
        IVehicleShareRepository shareRepository)
    {
        _vehicleRepository = vehicleRepository;
        _shareRepository = shareRepository;
    }

    public async Task<VehicleOwnershipResult> Handle(ValidateVehicleOwnershipQuery request, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleRepository.GetByIdOrCodeAsync(request.VehicleId, cancellationToken);
        if (vehicle == null)
        {
            return new VehicleOwnershipResult(false, "Phương tiện không tồn tại trong hệ thống.");
        }

        if (!Guid.TryParse(request.UserId, out var expectedUserId))
        {
            return new VehicleOwnershipResult(false, "ID người dùng không hợp lệ.");
        }

        var isOwner = vehicle.UserId == expectedUserId;
        var isShared = !isOwner && await _shareRepository.HasActiveShareAsync(vehicle.Id, expectedUserId, cancellationToken);

        if (!isOwner && !isShared)
        {
            return new VehicleOwnershipResult(false, "Phương tiện này không thuộc quyền sở hữu hoặc chia sẻ của người dùng chỉ định.");
        }

        return new VehicleOwnershipResult(
            true,
            isOwner ? "Xác thực sở hữu phương tiện thành công." : "Xác thực quyền sử dụng xe được chia sẻ thành công.");
    }
}

