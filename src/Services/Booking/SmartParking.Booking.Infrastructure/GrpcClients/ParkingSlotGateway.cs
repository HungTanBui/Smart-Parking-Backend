using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Pricing;

namespace SmartParking.Booking.Infrastructure.GrpcClients;

/// <summary>
/// gRPC gateway client communicating with the Parking microservice for slot management and pricing queries.
/// </summary>
public class ParkingSlotGateway : IParkingSlotGateway
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);

    private readonly ParkingLotGrpc.ParkingLotGrpcClient _client;
    private readonly ILogger<ParkingSlotGateway> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="ParkingSlotGateway"/>.
    /// </summary>
    /// <param name="client">The generated gRPC client for ParkingLot service.</param>
    /// <param name="logger">Logger.</param>
    public ParkingSlotGateway(ParkingLotGrpc.ParkingLotGrpcClient client, ILogger<ParkingSlotGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<BookableSlotInfo?> GetBookableSlotAsync(Guid slotId, Guid? parkingLotId = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetBookableSlotAsync(
                new GetBookableSlotRequest
                {
                    SlotId = slotId.ToString(),
                    ParkingLotId = parkingLotId?.ToString() ?? string.Empty
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            // Parking answers Found=true with an empty SlotId for a slot of another lot (B-03).
            if (!response.Found || !Guid.TryParse(response.SlotId, out var foundSlotId))
            {
                return null;
            }

            return new BookableSlotInfo(
                foundSlotId,
                response.SlotCode,
                Guid.TryParse(response.FloorId, out var fId) ? fId : Guid.Empty,
                response.FloorNumber,
                Guid.TryParse(response.ZoneId, out var zId) ? zId : Guid.Empty,
                string.Empty,
                response.VehicleType,
                response.CurrentStatus,
                Guid.TryParse(response.ParkingLotId, out var lotId) ? lotId : Guid.Empty,
                response.ParkingLotName,
                IsActive: true,
                IsBookable: response.IsBookable,
                Reason: response.Reason);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
        catch (RpcException ex)
        {
            _logger.LogError(ex, "Failed to call GetBookableSlot for SlotId {SlotId}", slotId);
            throw new ServiceUnavailableException("Không thể kết nối đến dịch vụ quản lý bãi đỗ xe.");
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BookableSlotInfo>> GetSlotsOfLotAsync(Guid parkingLotId, int? floorNumber = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetSlotsOfLotAsync(
                new GetSlotsOfLotRequest
                {
                    ParkingLotId = parkingLotId.ToString(),
                    FloorNumber = floorNumber ?? 0
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            var list = new List<BookableSlotInfo>(response.Slots.Count);
            foreach (var s in response.Slots)
            {
                list.Add(new BookableSlotInfo(
                    Guid.Parse(s.SlotId),
                    s.SlotCode,
                    Guid.TryParse(s.FloorId, out var fId) ? fId : Guid.Empty,
                    s.FloorNumber,
                    Guid.TryParse(s.ZoneId, out var zId) ? zId : Guid.Empty,
                    s.ZoneName,
                    s.SlotType,
                    s.CurrentStatus,
                    Guid.TryParse(response.ParkingLotId, out var lotId) ? lotId : parkingLotId,
                    response.ParkingLotName,
                    IsActive: s.IsActive,
                    IsBookable: s.IsActive && !string.Equals(s.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase),
                    Reason: string.Empty));
            }

            return list;
        }
        catch (RpcException ex)
        {
            _logger.LogError(ex, "Failed to call GetSlotsOfLot for LotId {LotId}", parkingLotId);
            throw new ServiceUnavailableException("Không thể kết nối đến dịch vụ quản lý bãi đỗ xe.");
        }
    }

    /// <inheritdoc/>
    public async Task<SlotHoldResult> HoldSlotAsync(
        Guid slotId,
        Guid reservationId,
        DateTime reservedUntilUtc,
        Guid userId,
        string plateNumber,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.HoldSlotAsync(
                new SmartParking.Shared.Grpc.ParkingLot.HoldSlotRequest
                {
                    SlotId = slotId.ToString(),
                    ReservationId = reservationId.ToString(),
                    UserId = userId.ToString(),
                    PlateNumber = plateNumber,
                    ReservedUntilUnixSeconds = new DateTimeOffset(reservedUntilUtc).ToUnixTimeSeconds()
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return new SlotHoldResult(
                response.Success,
                response.Message,
                response.SlotCode,
                Guid.TryParse(response.FloorId, out var fId) ? fId : Guid.Empty,
                Guid.TryParse(response.ZoneId, out var zId) ? zId : Guid.Empty);
        }
        catch (RpcException ex)
        {
            _logger.LogError(ex, "Failed to call HoldSlot for SlotId {SlotId}", slotId);
            return new SlotHoldResult(false, "Không thể kết nối đến dịch vụ Parking để giữ chỗ.", string.Empty, Guid.Empty, Guid.Empty);
        }
    }

    /// <inheritdoc/>
    public Task<bool> ReleaseSlotHoldAsync(Guid slotId, Guid reservationId, CancellationToken cancellationToken = default)
        => ReleaseAsync(slotId, reservationId, string.Empty, cancellationToken);

    /// <inheritdoc/>
    public Task<bool> ReleaseSlotHoldForPlateAsync(Guid slotId, Guid reservationId, string plateNumber, CancellationToken cancellationToken = default)
        => ReleaseAsync(slotId, reservationId, plateNumber, cancellationToken);

    private async Task<bool> ReleaseAsync(Guid slotId, Guid reservationId, string plateNumber, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.ReleaseSlotHoldAsync(
                new ReleaseSlotHoldRequest
                {
                    SlotId = slotId.ToString(),
                    ReservationId = reservationId.ToString(),
                    PlateNumber = plateNumber
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return response.Success;
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Failed to call ReleaseSlotHold for SlotId {SlotId}", slotId);
            return false;
        }
    }

    /// <summary>
    /// Retrieves the tariff in force for a lot with its weekly peak schedule.
    /// </summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Pricing terms; the default tariff without peak windows when the lot is unknown or Parking cannot be reached.</returns>
    public async Task<PricingTerms> GetLotPricingAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetLotPricingAsync(
                new GetLotPricingRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            if (!response.Found)
            {
                throw new ServiceUnavailableException("Chưa thể tải biểu phí hiện hành của bãi đỗ xe. Vui lòng thử lại sau.");
            }

            TimeOnly ParseTime(string timeStr, TimeOnly fallback) =>
                TimeOnly.TryParse(timeStr, out var parsed) ? parsed : fallback;

            return new PricingTerms(
                GraceMinutes: response.GraceMinutes > 0 ? response.GraceMinutes : 15,
                RoundingMinutes: response.RoundingMinutes > 0 ? response.RoundingMinutes : 15,
                FirstBlockMinutes: response.FirstBlockMinutes > 0 ? response.FirstBlockMinutes : 90,
                // A price of 0 is a free lot (Q7); only a negative price is unusable
                FirstBlockPrice: response.FirstBlockPriceVnd >= 0 ? response.FirstBlockPriceVnd : 30_000,
                HourlyPrice: response.HourlyPriceVnd >= 0 ? response.HourlyPriceVnd : 10_000,
                ExtendedBlockMinutes: response.ExtendedBlockMinutes > 0 ? response.ExtendedBlockMinutes : 720,
                ExtendedBlockPrice: response.ExtendedBlockPriceVnd >= 0 ? response.ExtendedBlockPriceVnd : 75_000,
                OvernightFee: response.OvernightFeeVnd >= 0 ? response.OvernightFeeVnd : 50_000,
                OvernightStart: ParseTime(response.OvernightStart, new TimeOnly(22, 0)),
                OvernightEnd: ParseTime(response.OvernightEnd, new TimeOnly(6, 0)),
                MonthlyFee: response.MonthlyFeeVnd > 0 ? response.MonthlyFeeVnd : 0)
            {
                PeakWindows = PeakWindowSpec.ParseAll(
                    response.PeakWindows.Select(m => (m.Start, m.End, (IEnumerable<int>)m.IsoDays, m.Multiplier)),
                    reason => _logger.LogWarning("Skipped a peak window of ParkingLotId {LotId}: {Reason}", parkingLotId, reason)),
                MaxDynamicMultiplier = ParseCap(response.MaxDynamicMultiplier)
            };
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Failed to fetch pricing for ParkingLotId {LotId}", parkingLotId);
            throw new ServiceUnavailableException("Không thể kết nối dịch vụ biểu phí bãi đỗ xe. Vui lòng thử lại sau.");
        }
    }

    /// <summary>
    /// Reads the lot cap: rounded to 2 decimals; missing (0), below 1.0 or not a number means the system-wide cap
    /// (the calculator also cuts anything above it).
    /// </summary>
    /// <param name="value">max_dynamic_multiplier from Parking.</param>
    /// <returns>The cap.</returns>
    private static decimal ParseCap(double value) =>
        double.IsFinite(value) && value >= 1.0 && value <= 100.0
            ? Math.Round((decimal)value, 2, MidpointRounding.AwayFromZero)
            : SegmentedFeeCalculator.AbsoluteMaxMultiplier;

    /// <inheritdoc/>
    public async Task<Guid?> GetLotManagerIdAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetParkingLotByIdAsync(
                new GetParkingLotByIdRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return Guid.TryParse(response.ManagerUserId, out var managerId) ? managerId : null;
        }
        catch (RpcException ex)
        {
            // Fail closed: an unreachable Parking service must not widen access to bookings.
            _logger.LogWarning(ex, "Failed to fetch manager of ParkingLotId {LotId}", parkingLotId);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> IsStaffOnDutyAsync(Guid staffUserId, Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.CheckStaffLotAssignmentAsync(
                new CheckStaffLotAssignmentRequest
                {
                    StaffUserId = staffUserId.ToString(),
                    ParkingLotId = parkingLotId.ToString()
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return response.IsAssigned;
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Failed to check assignment of staff {StaffId} at ParkingLotId {LotId}", staffUserId, parkingLotId);
            return false;
        }
    }

    /// <summary>
    /// Asks the Parking service whether the user has accepted the parking policy currently in force at the lot.
    /// </summary>
    /// <param name="userId">Customer who is booking.</param>
    /// <param name="parkingLotId">Lot being booked.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c>/<c>false</c> for accepted or not; <c>null</c> when Parking does not know the lot (or it is inactive).</returns>
    public async Task<bool?> HasAcceptedLotPolicyAsync(Guid userId, Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.HasAcceptedLotPolicyAsync(
                new HasAcceptedLotPolicyRequest
                {
                    UserId = userId.ToString(),
                    LotId = parkingLotId.ToString()
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return response.Accepted;
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
        catch (RpcException ex)
        {
            // Fail closed: without an answer from Parking the reservation must not go ahead.
            _logger.LogError(ex, "Failed to call HasAcceptedLotPolicy for LotId {LotId}", parkingLotId);
            throw new ServiceUnavailableException("Không thể kết nối đến dịch vụ quản lý bãi đỗ xe.");
        }
    }
}
