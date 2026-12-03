using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Shared.Grpc.Booking;
using SmartParking.Shared.Grpc.Session;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Infrastructure.Usage;

/// <summary>
/// Checks whether a vehicle has an open parking session (Session.API) or an active reservation (Booking.API) via internal gRPC.
/// </summary>
public sealed class GrpcVehicleUsageChecker : IVehicleUsageChecker
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly SessionGrpc.SessionGrpcClient _sessionClient;
    private readonly BookingGrpc.BookingGrpcClient _bookingClient;
    private readonly ILogger<GrpcVehicleUsageChecker> _logger;

    public GrpcVehicleUsageChecker(
        IVehicleRepository vehicleRepository,
        SessionGrpc.SessionGrpcClient sessionClient,
        BookingGrpc.BookingGrpcClient bookingClient,
        ILogger<GrpcVehicleUsageChecker> logger)
    {
        _vehicleRepository = vehicleRepository;
        _sessionClient = sessionClient;
        _bookingClient = bookingClient;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<bool> IsInUseAsync(Guid vehicleId, CancellationToken cancellationToken = default)
    {
        var vehicle = await _vehicleRepository.GetByIdAsync(vehicleId, cancellationToken);
        if (vehicle is null)
        {
            return false;
        }

        var plate = string.IsNullOrWhiteSpace(vehicle.LicensePlate)
            ? vehicle.NormalizedLicensePlate
            : vehicle.LicensePlate;

        try
        {
            var sessionResp = await _sessionClient.HasActiveSessionByPlateAsync(
                new HasActiveSessionByPlateRequest { PlateNumber = plate },
                cancellationToken: cancellationToken);
            if (sessionResp.HasActiveSession)
            {
                return true;
            }
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "SessionGrpc.HasActiveSessionByPlate failed for vehicle {VehicleId}", vehicleId);
            throw;
        }

        try
        {
            var bookingResp = await _bookingClient.HasActiveBookingByPlateAsync(
                new HasActiveBookingByPlateRequest { PlateNumber = plate },
                cancellationToken: cancellationToken);
            if (bookingResp.HasActiveBooking)
            {
                return true;
            }
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "BookingGrpc.HasActiveBookingByPlate failed for vehicle {VehicleId}", vehicleId);
            throw;
        }

        return false;
    }
}

