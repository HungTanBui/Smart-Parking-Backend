using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Grpc.Vehicle;
using SmartParking.Shared.Pricing;

namespace SmartParking.Session.Infrastructure.GrpcClients;

public class ParkingLotGrpcGateway : IParkingLotGrpcGateway
{
    /// <inheritdoc />
    public async Task<bool> ReleaseSlotHoldAsync(Guid slotId, Guid reservationId, string? plateNumber = null, CancellationToken cancellationToken = default)
    {
        var response = await _client.ReleaseSlotHoldAsync(
            new ReleaseSlotHoldRequest { SlotId = slotId.ToString(), ReservationId = reservationId.ToString(), PlateNumber = plateNumber ?? string.Empty },
            deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);
        return response.Success;
    }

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

            var pricing = SessionPricingSnapshotMapper.FromTariff(
                response.GraceMinutes, response.RoundingMinutes, response.FirstBlockMinutes, response.FirstBlockPriceVnd,
                response.HourlyPriceVnd, response.OvernightFeeVnd, response.ExtendedBlockMinutes, response.ExtendedBlockPriceVnd,
                response.OvernightStart, response.OvernightEnd);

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

            var pricing = SessionPricingSnapshotMapper.FromTariff(
                response.GraceMinutes, response.RoundingMinutes, response.FirstBlockMinutes, response.FirstBlockPriceVnd,
                response.HourlyPriceVnd, response.OvernightFeeVnd, response.ExtendedBlockMinutes, response.ExtendedBlockPriceVnd,
                response.OvernightStart, response.OvernightEnd, response.DynamicMultiplier, response.PeakWindows);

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
            if (ex is RpcException { StatusCode: StatusCode.AlreadyExists })
            {
                throw new SmartParking.Session.Application.Common.Exceptions.SlotOccupiedException();
            }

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
    public Task<ReleaseSlotResult> ReleaseSlotAsync(
        Guid slotId,
        string slotCode,
        Guid parkingLotId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        return ReleaseSlotInternalAsync(slotId, slotCode, parkingLotId, sessionId, null, cancellationToken);
    }

    /// <summary>
    /// Calls Parking gRPC to release a slot only if it is still associated with the session's license plate.
    /// </summary>
    /// <param name="slotId">The slot ID.</param>
    /// <param name="slotCode">The slot code.</param>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="sessionId">The parking session ID.</param>
    /// <param name="licensePlate">Expected license plate from the session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result indicating whether Parking confirmed slot release.</returns>
    public async Task<ReleaseSlotResult?> ReleaseSlotForPlateAsync(
        Guid slotId,
        string slotCode,
        Guid parkingLotId,
        Guid sessionId,
        string? licensePlate,
        CancellationToken cancellationToken = default)
    {
        return await ReleaseSlotInternalAsync(slotId, slotCode, parkingLotId, sessionId, licensePlate, cancellationToken);
    }

    private async Task<ReleaseSlotResult> ReleaseSlotInternalAsync(
        Guid slotId,
        string slotCode,
        Guid parkingLotId,
        Guid sessionId,
        string? licensePlate,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.ReleaseSlotAsync(
                new ReleaseSlotRequest
                {
                    SlotId = slotId != Guid.Empty ? slotId.ToString() : string.Empty,
                    SlotCode = slotCode,
                    ParkingLotId = parkingLotId != Guid.Empty ? parkingLotId.ToString() : string.Empty,
                    BookingId = sessionId.ToString(),
                    LicensePlate = licensePlate?.Trim() ?? string.Empty
                },
                cancellationToken: cancellationToken);

            return new ReleaseSlotResult(response.Success, response.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "ParkingLotGrpc.ReleaseSlot failed for SlotCode={SlotCode}.", slotCode);
            return new ReleaseSlotResult(false, $"Không thể kết nối Parking Service để giải phóng ô {slotCode}.");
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

    /// <summary>
    /// Calls the remote Parking gRPC service to read the lot's manager and compares it with the given user.
    /// </summary>
    /// <param name="managerUserId">The manager user ID taken from the token.</param>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Result indicating whether the user manages the lot; not a manager when the lot is missing or Parking is down.</returns>
    public async Task<LotManagerCheckResult> CheckLotManagerAsync(
        Guid managerUserId,
        Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetParkingLotByIdAsync(
                new GetParkingLotByIdRequest { ParkingLotId = parkingLotId.ToString() },
                cancellationToken: cancellationToken);

            // Parking also resolves lots by code, so the returned id must be the requested lot.
            var isSameLot = Guid.TryParse(response.ParkingLotId, out var lotGuid) && lotGuid == parkingLotId;
            var isManager = isSameLot
                && Guid.TryParse(response.ManagerUserId, out var managerGuid)
                && managerGuid == managerUserId;

            return new LotManagerCheckResult(isManager, isManager ? null : SessionMessages.LotNotManagedByUser);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return new LotManagerCheckResult(false, SessionMessages.LotNotManagedByUser);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ParkingLotGrpc.GetParkingLotById failed for Manager={ManagerId}, Lot={LotId}.", managerUserId, parkingLotId);
            return new LotManagerCheckResult(false, SessionMessages.LotOwnershipCheckUnavailable);
        }
    }

    /// <summary>
    /// Retrieves the display name of a parking lot by its identifier via gRPC.
    /// </summary>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The parking lot name if found; otherwise null.</returns>
    public async Task<string?> GetParkingLotNameAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        if (parkingLotId == Guid.Empty)
        {
            return null;
        }

        try
        {
            var response = await _client.GetParkingLotByIdAsync(
                new GetParkingLotByIdRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.AddSeconds(2), cancellationToken: cancellationToken);

            return string.IsNullOrWhiteSpace(response.Name) ? null : response.Name.Trim();
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "ParkingLotGrpc.GetParkingLotById failed while resolving lot name for Lot={LotId}.", parkingLotId);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<WrongSlotRelease> ReleaseWrongSlotAsync(Guid lotId, Guid slotId, string misplacedCode,
        string plate, Guid? violationId, CancellationToken cancellationToken)
    {
        var result = await _client.ReleaseWrongSlotAsync(new ReleaseWrongSlotRequest
        {
            ParkingLotId = lotId.ToString(),
            OriginalSlotId = slotId.ToString(),
            MisplacedSlotCode = misplacedCode,
            LicensePlate = plate,
            ViolationId = violationId?.ToString() ?? string.Empty,
            ValidateOnly = !violationId.HasValue
        }, cancellationToken: cancellationToken);
        return new WrongSlotRelease(result.Success, result.Message,
            Guid.TryParse(result.MisplacedSlotId, out var id) ? id : null);
    }

    /// <inheritdoc />
    public async Task<AssignPenaltySlotResult> AssignPenaltySlotAsync(
        Guid parkingLotId,
        string misplacedSlotCode,
        string licensePlate,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.AssignPenaltySlotAsync(
                new AssignPenaltySlotRequest
                {
                    ParkingLotId = parkingLotId.ToString(),
                    MisplacedSlotCode = misplacedSlotCode.Trim(),
                    LicensePlate = licensePlate.Trim()
                },
                cancellationToken: cancellationToken);

            return new AssignPenaltySlotResult(
                response.Success,
                response.Message,
                Guid.TryParse(response.MisplacedSlotId, out var misplacedId) ? misplacedId : null,
                string.IsNullOrWhiteSpace(response.MisplacedSlotCode) ? null : response.MisplacedSlotCode,
                Guid.TryParse(response.TargetPenaltySlotId, out var penaltyId) ? penaltyId : null,
                string.IsNullOrWhiteSpace(response.TargetPenaltySlotCode) ? null : response.TargetPenaltySlotCode);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ParkingLotGrpc.AssignPenaltySlot failed for Lot={LotId}, Slot={SlotCode}.", parkingLotId, misplacedSlotCode);
            return new AssignPenaltySlotResult(false, "Không thể kết nối Parking Service để chỉ định ô phạt.");
        }
    }

    /// <inheritdoc />
    public async Task<CompleteRelocationResult> CompleteRelocationAsync(
        Guid parkingLotId,
        Guid originalSlotId,
        Guid targetPenaltySlotId,
        Guid misplacedSlotId,
        string licensePlate,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.CompleteRelocationAsync(
                new CompleteRelocationRequest
                {
                    ParkingLotId = parkingLotId.ToString(),
                    OriginalSlotId = originalSlotId.ToString(),
                    TargetPenaltySlotId = targetPenaltySlotId.ToString(),
                    MisplacedSlotId = misplacedSlotId.ToString(),
                    LicensePlate = licensePlate.Trim(),
                    SessionId = sessionId.ToString()
                },
                cancellationToken: cancellationToken);

            return new CompleteRelocationResult(response.Success, response.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ParkingLotGrpc.CompleteRelocation failed for Session={SessionId}.", sessionId);
            return new CompleteRelocationResult(false, "Không thể kết nối Parking Service để hoàn tất di dời.");
        }
    }

    /// <inheritdoc />
    public async Task<ReleasePenaltyHoldResult> ReleasePenaltyHoldAsync(
        Guid parkingLotId,
        Guid targetPenaltySlotId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.ReleasePenaltyHoldAsync(
                new ReleasePenaltyHoldRequest
                {
                    ParkingLotId = parkingLotId.ToString(),
                    TargetPenaltySlotId = targetPenaltySlotId.ToString()
                },
                deadline: DateTime.UtcNow.AddSeconds(3),
                cancellationToken: cancellationToken);

            return new ReleasePenaltyHoldResult(response.Success, response.Message);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ParkingLotGrpc.ReleasePenaltyHold failed for Slot={SlotId}.", targetPenaltySlotId);
            return new ReleasePenaltyHoldResult(false, "Không thể giải phóng tạm giữ ô phạt.");
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListLotStaffUserIdsAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        if (parkingLotId == Guid.Empty)
        {
            return Array.Empty<Guid>();
        }

        try
        {
            var response = await _client.ListLotStaffAssignmentsAsync(
                new ListLotStaffAssignmentsRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.AddSeconds(3),
                cancellationToken: cancellationToken);

            var userIds = new HashSet<Guid>();
            foreach (var assignment in response.Assignments)
            {
                if (Guid.TryParse(assignment.StaffUserId, out var staffId) && staffId != Guid.Empty)
                {
                    userIds.Add(staffId);
                }

                if (!string.IsNullOrWhiteSpace(assignment.LotManagerUserId) &&
                    Guid.TryParse(assignment.LotManagerUserId, out var managerId) &&
                    managerId != Guid.Empty)
                {
                    userIds.Add(managerId);
                }
            }

            return userIds.ToList();
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "ParkingLotGrpc.ListLotStaffAssignments failed for Lot={LotId}.", parkingLotId);
            return Array.Empty<Guid>();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "ParkingLotGrpc.ListLotStaffAssignments threw unexpected error for Lot={LotId}.", parkingLotId);
            return Array.Empty<Guid>();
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
                deadline: DateTime.UtcNow.AddSeconds(2), cancellationToken: cancellationToken);

            Guid? ownerGuid = Guid.TryParse(response.OwnerUserId, out var parsed) ? parsed : null;
            return new RegisteredVehicleInfo(
                VehicleId: response.VehicleId,
                OwnerUserId: ownerGuid,
                LicensePlate: response.LicensePlate,
                VehicleType: response.VehicleType,
                AutoPayment: response.IsActive && response.AutoPayment);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug(ex, "VehicleGrpc.GetVehicleByPlate skipped or unavailable for plate {Plate}.", licensePlate);
            return null;
        }
    }
}

/// <summary>
/// Builds the pricing snapshot from the tariff fields Parking sends over gRPC.
/// </summary>
public static class SessionPricingSnapshotMapper
{
    /// <summary>
    /// Maps raw tariff values to a snapshot. Prices of 0 are a free tariff set by the lot owner and are kept;
    /// only negative prices, non-positive minute settings and empty overnight times fall back to the defaults.
    /// The dynamic multiplier is kept within 1.0–1.5 (BR-PAY-05); 0 (not sent by an older Parking) means 1.0.
    /// </summary>
    /// <param name="graceMinutes">Free minutes after entry.</param>
    /// <param name="roundingMinutes">Rounding step in minutes.</param>
    /// <param name="firstBlockMinutes">Length of the first block in minutes.</param>
    /// <param name="firstBlockPriceVnd">Price of the first block in VND.</param>
    /// <param name="hourlyPriceVnd">Price per started hour after the first block in VND.</param>
    /// <param name="overnightFeeVnd">Fee per overnight window in VND.</param>
    /// <param name="extendedBlockMinutes">Length of each block after 24 hours in minutes.</param>
    /// <param name="extendedBlockPriceVnd">Price of each block after 24 hours in VND.</param>
    /// <param name="overnightStart">Start of the overnight window ("HH:mm").</param>
    /// <param name="overnightEnd">End of the overnight window ("HH:mm").</param>
    /// <param name="dynamicMultiplier">Dynamic price factor decided by Parking at check-in.</param>
    /// <param name="peakWindows">Peak schedule locked at check-in; unreadable windows are skipped.</param>
    /// <returns>The snapshot stored on the session at check-in.</returns>
    public static SessionPricingSnapshot FromTariff(
        int graceMinutes,
        int roundingMinutes,
        int firstBlockMinutes,
        long firstBlockPriceVnd,
        long hourlyPriceVnd,
        long overnightFeeVnd,
        int extendedBlockMinutes,
        long extendedBlockPriceVnd,
        string? overnightStart,
        string? overnightEnd,
        double dynamicMultiplier = 0,
        IEnumerable<PeakWindowMessage>? peakWindows = null)
    {
        var fallback = SessionPricingSnapshot.Default;
        return new SessionPricingSnapshot(
            GraceMinutes: graceMinutes > 0 ? graceMinutes : fallback.GraceMinutes,
            RoundingMinutes: roundingMinutes > 0 ? roundingMinutes : fallback.RoundingMinutes,
            FirstBlockMinutes: firstBlockMinutes > 0 ? firstBlockMinutes : fallback.FirstBlockMinutes,
            FirstBlockPriceVnd: firstBlockPriceVnd >= 0 ? firstBlockPriceVnd : fallback.FirstBlockPriceVnd,
            HourlyPriceVnd: hourlyPriceVnd >= 0 ? hourlyPriceVnd : fallback.HourlyPriceVnd,
            OvernightFeeVnd: overnightFeeVnd >= 0 ? overnightFeeVnd : fallback.OvernightFeeVnd,
            ExtendedBlockMinutes: extendedBlockMinutes > 0 ? extendedBlockMinutes : fallback.ExtendedBlockMinutes,
            ExtendedBlockPriceVnd: extendedBlockPriceVnd >= 0 ? extendedBlockPriceVnd : fallback.ExtendedBlockPriceVnd,
            OvernightStart: !string.IsNullOrWhiteSpace(overnightStart) ? overnightStart : fallback.OvernightStart,
            OvernightEnd: !string.IsNullOrWhiteSpace(overnightEnd) ? overnightEnd : fallback.OvernightEnd,
            DynamicMultiplier: NormalizeMultiplier(dynamicMultiplier),
            // Check-in always passes the schedule locked at entry (possibly empty): peak hours are billed by segment.
            // Callers without a schedule (slot availability, quotes) keep null.
            PeakWindows: peakWindows is null
                ? null
                : PeakWindowSpec.ParseAll(peakWindows.Select(m => (m.Start, m.End, (IEnumerable<int>)m.IsoDays, m.Multiplier))));
    }

    /// <summary>
    /// Keeps the dynamic multiplier within 1.0–1.5 (BR-PAY-05); 0, NaN or anything below 1.0 means the normal price.
    /// </summary>
    /// <param name="value">Multiplier sent by Parking.</param>
    /// <returns>The multiplier stored on the session, two decimals.</returns>
    private static decimal NormalizeMultiplier(double value)
    {
        if (double.IsNaN(value) || value <= 1.0)
        {
            return 1.0m;
        }

        return Math.Round((decimal)Math.Min(value, (double)SegmentedFeeCalculator.AbsoluteMaxMultiplier), 2);
    }
}
