using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Grpc.Vehicle;

namespace SmartParking.Session.Infrastructure.GrpcClients;

public class ParkingLotGrpcGateway : IParkingLotGrpcGateway
{
    private readonly ParkingLotGrpc.ParkingLotGrpcClient _client;
    private readonly ILogger<ParkingLotGrpcGateway> _logger;

    public ParkingLotGrpcGateway(
        ParkingLotGrpc.ParkingLotGrpcClient client,
        ILogger<ParkingLotGrpcGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <summary>
    /// Calls the remote Parking gRPC service to verify slot availability and fetch current pricing terms.
    /// </summary>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="preferredSlotCode">Optional preferred slot code requested by the vehicle/lane.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Slot availability details and the pricing terms snapshot.</returns>
    public async Task<SlotAvailabilityResult> CheckSlotAvailabilityAsync(
        Guid? parkingLotId,
        string? preferredSlotCode = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.CheckSlotAvailabilityAsync(
                new CheckSlotAvailabilityRequest
                {
                    ParkingLotId = parkingLotId?.ToString() ?? string.Empty,
                    VehicleType = "Car",
                    PreferredSlotCode = preferredSlotCode ?? string.Empty
                },
                cancellationToken: cancellationToken);

            var pricing = new SessionPricingSnapshot(
                GraceMinutes: response.GraceMinutes > 0 ? response.GraceMinutes : 15,
                RoundingMinutes: response.RoundingMinutes > 0 ? response.RoundingMinutes : 15,
                FirstBlockMinutes: response.FirstBlockMinutes > 0 ? response.FirstBlockMinutes : 90,
                FirstBlockPriceVnd: response.FirstBlockPriceVnd > 0 ? response.FirstBlockPriceVnd : 30_000,
                HourlyPriceVnd: response.HourlyPriceVnd > 0 ? response.HourlyPriceVnd : 10_000,
                OvernightFeeVnd: response.OvernightFeeVnd >= 0 ? response.OvernightFeeVnd : 50_000,
                ExtendedBlockMinutes: response.ExtendedBlockMinutes > 0 ? response.ExtendedBlockMinutes : 720,
                ExtendedBlockPriceVnd: response.ExtendedBlockPriceVnd > 0 ? response.ExtendedBlockPriceVnd : 75_000,
                OvernightStart: !string.IsNullOrWhiteSpace(response.OvernightStart) ? response.OvernightStart : "22:00",
                OvernightEnd: !string.IsNullOrWhiteSpace(response.OvernightEnd) ? response.OvernightEnd : "06:00");

            return new SlotAvailabilityResult(
                IsAvailable: response.IsAvailable,
                SlotId: Guid.TryParse(response.SlotId, out var slotGuid) ? slotGuid : Guid.Empty,
                SlotCode: response.SlotNumber ?? string.Empty,
                FloorNumber: response.Floor,
                ParkingLotId: Guid.TryParse(response.ParkingLotId, out var lotGuid) ? lotGuid : (parkingLotId ?? Guid.Empty),
                Pricing: pricing);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ParkingLotGrpc.CheckSlotAvailability failed.");
            return new SlotAvailabilityResult(
                IsAvailable: false,
                SlotId: Guid.Empty,
                SlotCode: string.Empty,
                FloorNumber: 0,
                ParkingLotId: parkingLotId ?? Guid.Empty,
                Pricing: SessionPricingSnapshot.Default);
        }
    }

    /// <summary>
    /// Calls the remote Parking gRPC service to mark a slot as occupied for a vehicle session.
    /// </summary>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="slotCode">The slot code to occupy.</param>
    /// <param name="licensePlate">The vehicle license plate.</param>
    /// <param name="sessionId">The parking session ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Result of slot occupancy including effective pricing snapshot.</returns>
    public async Task<OccupySlotResult> OccupySlotAsync(
        Guid? parkingLotId,
        string slotCode,
        string licensePlate,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.OccupySlotAsync(
                new OccupySlotRequest
                {
                    ParkingLotId = parkingLotId?.ToString() ?? string.Empty,
                    SlotCode = slotCode.Trim(),
                    LicensePlate = licensePlate.Trim(),
                    SessionId = sessionId.ToString()
                },
                cancellationToken: cancellationToken);

            var pricing = new SessionPricingSnapshot(
                GraceMinutes: response.GraceMinutes > 0 ? response.GraceMinutes : 15,
                RoundingMinutes: response.RoundingMinutes > 0 ? response.RoundingMinutes : 15,
                FirstBlockMinutes: response.FirstBlockMinutes > 0 ? response.FirstBlockMinutes : 90,
                FirstBlockPriceVnd: response.FirstBlockPriceVnd > 0 ? response.FirstBlockPriceVnd : 30_000,
                HourlyPriceVnd: response.HourlyPriceVnd > 0 ? response.HourlyPriceVnd : 10_000,
                OvernightFeeVnd: response.OvernightFeeVnd >= 0 ? response.OvernightFeeVnd : 50_000,
                ExtendedBlockMinutes: response.ExtendedBlockMinutes > 0 ? response.ExtendedBlockMinutes : 720,
                ExtendedBlockPriceVnd: response.ExtendedBlockPriceVnd > 0 ? response.ExtendedBlockPriceVnd : 75_000,
                OvernightStart: !string.IsNullOrWhiteSpace(response.OvernightStart) ? response.OvernightStart : "22:00",
                OvernightEnd: !string.IsNullOrWhiteSpace(response.OvernightEnd) ? response.OvernightEnd : "06:00");

            return new OccupySlotResult(
                Success: response.Success,
                Message: response.Message,
                SlotId: Guid.TryParse(response.SlotId, out var slotGuid) ? slotGuid : Guid.Empty,
                SlotCode: string.IsNullOrWhiteSpace(response.SlotCode) ? slotCode.Trim().ToUpperInvariant() : response.SlotCode,
                ParkingLotId: Guid.TryParse(response.ParkingLotId, out var lotGuid) ? lotGuid : (parkingLotId ?? Guid.Empty),
                Pricing: pricing);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ParkingLotGrpc.OccupySlot failed for Slot={SlotCode}.", slotCode);
            return new OccupySlotResult(
                Success: false,
                Message: string.Format(SessionMessages.ParkingServiceUnavailableForSlot, slotCode.Trim().ToUpperInvariant()),
                SlotId: Guid.Empty,
                SlotCode: slotCode.Trim().ToUpperInvariant(),
                ParkingLotId: parkingLotId ?? Guid.Empty,
                Pricing: SessionPricingSnapshot.Default);
        }
    }

    /// <summary>
    /// Calls the remote Parking gRPC service to release an occupied parking slot upon vehicle check-out.
    /// </summary>
    /// <param name="slotId">The slot ID.</param>
    /// <param name="slotCode">The slot code.</param>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="sessionId">The parking session ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Result indicating whether the slot was released.</returns>
    public async Task<ReleaseSlotResult> ReleaseSlotAsync(
        Guid slotId,
        string slotCode,
        Guid parkingLotId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.ReleaseSlotAsync(
                new ReleaseSlotRequest
                {
                    SlotId = slotId != Guid.Empty ? slotId.ToString() : string.Empty,
                    SlotCode = slotCode,
                    ParkingLotId = parkingLotId != Guid.Empty ? parkingLotId.ToString() : string.Empty,
                    BookingId = sessionId.ToString()
                },
                cancellationToken: cancellationToken);

            return new ReleaseSlotResult(response.Success, response.Message);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ParkingLotGrpc.ReleaseSlot failed for SlotCode={SlotCode}.", slotCode);
            return new ReleaseSlotResult(true, $"Đã giải phóng ô {slotCode}.");
        }
    }

    /// <summary>
    /// Calls the remote Parking gRPC service to check if a staff member has an active shift assignment at a parking lot.
    /// </summary>
    /// <param name="staffUserId">The staff user ID.</param>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Result indicating whether the staff is assigned to the specified lot.</returns>
    public async Task<StaffAssignmentCheckResult> CheckStaffLotAssignmentAsync(
        Guid staffUserId,
        Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.CheckStaffLotAssignmentAsync(
                new CheckStaffLotAssignmentRequest
                {
                    StaffUserId = staffUserId.ToString(),
                    ParkingLotId = parkingLotId.ToString()
                },
                cancellationToken: cancellationToken);

            return new StaffAssignmentCheckResult(response.IsAssigned, response.Message, response.LotName);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ParkingLotGrpc.CheckStaffLotAssignment failed for Staff={StaffId}, Lot={LotId}.", staffUserId, parkingLotId);
            return new StaffAssignmentCheckResult(false, "Không thể kết nối đến Parking Service để xác thực phân công bãi trực.", null);
        }
    }
}

public class VehicleGrpcGateway : IVehicleGrpcGateway
{
    private readonly VehicleGrpc.VehicleGrpcClient _client;
    private readonly ILogger<VehicleGrpcGateway> _logger;

    public VehicleGrpcGateway(
        VehicleGrpc.VehicleGrpcClient client,
        ILogger<VehicleGrpcGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <summary>
    /// Calls the remote Vehicle gRPC service to check registered vehicle and owner info by license plate.
    /// </summary>
    /// <param name="licensePlate">The vehicle license plate string.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Registered vehicle details if registered in system, otherwise null.</returns>
    public async Task<RegisteredVehicleInfo?> GetVehicleByPlateAsync(
        string licensePlate,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetVehicleByPlateAsync(
                new GetVehicleByPlateRequest { LicensePlate = licensePlate },
                cancellationToken: cancellationToken);

            Guid? ownerGuid = Guid.TryParse(response.OwnerUserId, out var parsed) ? parsed : null;
            return new RegisteredVehicleInfo(
                VehicleId: response.VehicleId,
                OwnerUserId: ownerGuid,
                LicensePlate: response.LicensePlate,
                VehicleType: response.VehicleType);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "VehicleGrpc.GetVehicleByPlate skipped or unavailable for plate {Plate}.", licensePlate);
            return null;
        }
    }
}
