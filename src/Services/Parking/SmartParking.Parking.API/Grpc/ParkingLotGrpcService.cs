using SmartParking.Shared.Contracts.Auditing;
using System.Globalization;
using Grpc.Core;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Application.Features.ParkingPolicies.Queries.HasAcceptedLotPolicy;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Shared.Contracts.Seed;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Grpc.Security;

namespace SmartParking.Parking.API.Grpc;

public class ParkingLotGrpcService : ParkingLotGrpc.ParkingLotGrpcBase
{
    private readonly ISender _sender;
    private readonly ILogger<ParkingLotGrpcService> _logger;
    private readonly ILotStatusChangedNotifier? _notifier;
    private readonly IConfiguration? _configuration;
    private readonly IHostEnvironment? _environment;

    /// <summary>
    /// Initializes a new instance of <see cref="ParkingLotGrpcService"/>.
    /// </summary>
    /// <param name="sender">MediatR command/query sender.</param>
    /// <param name="logger">Service logger.</param>
    /// <param name="notifier">Optional SignalR notifier for real-time lot dashboard updates.</param>
    /// <param name="configuration">Optional host configuration used to evaluate Demo mode gating.</param>
    /// <param name="environment">Optional host environment used to evaluate Development Demo mode gating.</param>
    public ParkingLotGrpcService(
        ISender sender,
        ILogger<ParkingLotGrpcService> logger,
        ILotStatusChangedNotifier? notifier = null,
        IConfiguration? configuration = null,
        IHostEnvironment? environment = null)
    {
        _sender = sender;
        _logger = logger;
        _notifier = notifier;
        _configuration = configuration;
        _environment = environment;
    }

    public override async Task<GetParkingLotByIdResponse> GetParkingLotById(
        GetParkingLotByIdRequest request,
        ServerCallContext context)
    {
        var summary = await _sender.Send(new GetParkingLotSummaryForGrpcQuery(request.ParkingLotId), context.CancellationToken);
        if (summary == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Parking lot '{request.ParkingLotId}' not found."));
        }

        return new GetParkingLotByIdResponse
        {
            ParkingLotId = summary.ParkingLotId.ToString(),
            Name = summary.Name,
            Address = summary.Address,
            TotalSlots = summary.TotalSlots,
            AvailableSlots = summary.AvailableSlots,
            IsActive = summary.IsActive,
            ManagerUserId = summary.ManagerUserId?.ToString() ?? string.Empty,
            Code = summary.Code,
            Latitude = (double)summary.Latitude,
            Longitude = (double)summary.Longitude,
            HasEntrance = summary.EntranceLatitude.HasValue && summary.EntranceLongitude.HasValue,
            EntranceLatitude = (double)(summary.EntranceLatitude ?? 0),
            EntranceLongitude = (double)(summary.EntranceLongitude ?? 0)
        };
    }

    public override async Task<CheckSlotAvailabilityResponse> CheckSlotAvailability(
        CheckSlotAvailabilityRequest request,
        ServerCallContext context)
    {
        var result = await _sender.Send(
            new CheckSlotAvailabilityForGrpcQuery(request.ParkingLotId, request.PreferredSlotCode),
            context.CancellationToken);

        if (result == null)
        {
            return new CheckSlotAvailabilityResponse { IsAvailable = false };
        }

        var response = new CheckSlotAvailabilityResponse
        {
            IsAvailable = result.IsAvailable,
            ParkingLotId = result.ParkingLotId?.ToString() ?? string.Empty,
            GraceMinutes = result.Pricing.GraceMinutes,
            RoundingMinutes = result.Pricing.RoundingMinutes,
            FirstBlockMinutes = result.Pricing.FirstBlockMinutes,
            FirstBlockPriceVnd = result.Pricing.FirstBlockPrice,
            HourlyPriceVnd = result.Pricing.HourlyPrice,
            OvernightFeeVnd = result.Pricing.OvernightFee,
            ExtendedBlockMinutes = result.Pricing.ExtendedBlockMinutes,
            ExtendedBlockPriceVnd = result.Pricing.ExtendedBlockPrice,
            OvernightStart = result.Pricing.OvernightStart.ToString("HH:mm"),
            OvernightEnd = result.Pricing.OvernightEnd.ToString("HH:mm")
        };

        if (result.IsAvailable && result.SlotId.HasValue)
        {
            response.SlotId = result.SlotId.Value.ToString();
            response.Floor = result.FloorNumber;
            response.SlotNumber = result.SlotCode ?? string.Empty;
        }

        return response;
    }

    public override async Task<ReserveSlotResponse> ReserveSlot(
        ReserveSlotRequest request,
        ServerCallContext context)
    {
        try
        {
            var updated = await _sender.Send(
                new UpdateSlotStatusCommand(
                    request.SlotId,
                    SlotStatus.Reserved,
                    Reason: $"Reserved for booking {request.BookingId}"),
                context.CancellationToken);

            return new ReserveSlotResponse
            {
                Success = true,
                Message = $"Đã giữ chỗ ô {updated.SlotCode}."
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ReserveSlot failed for SlotId={SlotId}", request.SlotId);
            return new ReserveSlotResponse { Success = false, Message = ex.Message };
        }
    }

    /// <summary>Occupies a slot and reports concurrent occupancy as a conflict.</summary>
    /// <param name="request">Slot and arriving vehicle.</param>
    /// <param name="context">Call context.</param>
    /// <returns>The actual slot and pricing snapshot.</returns>
    public override async Task<OccupySlotResponse> OccupySlot(
        OccupySlotRequest request,
        ServerCallContext context)
    {
        try
        {
            var prep = await _sender.Send(
                new PrepareOccupySlotQuery(request.ParkingLotId, request.SlotCode, request.SessionId),
                context.CancellationToken);

            if (!prep.FoundSlot || string.IsNullOrWhiteSpace(prep.SlotCodeToUse))
            {
                return new OccupySlotResponse
                {
                    Success = false,
                    Message = "Không tìm thấy ô đỗ trống khả dụng trong bãi."
                };
            }

            var updated = await _sender.Send(
                new UpdateSlotStatusCommand(
                    prep.SlotCodeToUse,
                    SlotStatus.Occupied,
                    PlateNumber: request.LicensePlate,
                    Reason: $"Check-in session {request.SessionId}",
                    LotId: prep.LotId),
                context.CancellationToken);

            var effectiveLotId = updated.ParkingLotId;
            return new OccupySlotResponse
            {
                Success = true,
                Message = $"Đã xếp xe {request.LicensePlate} vào ô {updated.SlotCode}.",
                SlotId = updated.Id.ToString(),
                SlotCode = updated.SlotCode,
                ParkingLotId = effectiveLotId.ToString(),
                GraceMinutes = prep.Pricing.GraceMinutes,
                RoundingMinutes = prep.Pricing.RoundingMinutes,
                FirstBlockMinutes = prep.Pricing.FirstBlockMinutes,
                FirstBlockPriceVnd = prep.Pricing.FirstBlockPrice,
                HourlyPriceVnd = prep.Pricing.HourlyPrice,
                OvernightFeeVnd = prep.Pricing.OvernightFee,
                ExtendedBlockMinutes = prep.Pricing.ExtendedBlockMinutes,
                ExtendedBlockPriceVnd = prep.Pricing.ExtendedBlockPrice,
                OvernightStart = prep.Pricing.OvernightStart.ToString("HH:mm"),
                OvernightEnd = prep.Pricing.OvernightEnd.ToString("HH:mm"),
                DynamicMultiplier = (double)prep.DynamicPricing.Multiplier,
                DynamicPricingReason = prep.DynamicPricing.Reason.ToString(),
                // Same tariff as the prices above, so Session bills by segment with the schedule locked at entry.
                // An unresolved lot has only the default tariff: no schedule, the normal price as in Sprint5.
                PeakWindows = { prep.LotId is { } resolvedLot && resolvedLot != Guid.Empty ? ToPeakWindowMessages(prep.Pricing) : [] }
            };
        }
        catch (Exception ex)
        {
            if (ex is SmartParking.Parking.Application.Common.Exceptions.ConflictException conflict &&
                (conflict.ErrorCode == "SLOT_OCCUPIED" || ex is SmartParking.Parking.Application.Common.Exceptions.ConcurrencyException))
            {
                throw new RpcException(new Status(StatusCode.AlreadyExists, ex.Message));
            }

            _logger.LogWarning(ex, "OccupySlot failed for SlotCode={SlotCode}, Plate={Plate}", request.SlotCode, PiiMask.Plate(request.LicensePlate));
            return new OccupySlotResponse { Success = false, Message = ex.Message };
        }
    }

    /// <summary>Validates or releases the assigned slot for a recorded wrong-slot vehicle.</summary>
    /// <param name="request">Lot, slots, vehicle plate and operation identifier.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>The Parking operation result.</returns>
    public override async Task<ReleaseWrongSlotResponse> ReleaseWrongSlot(ReleaseWrongSlotRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId, out var lotId) || lotId == Guid.Empty ||
            !Guid.TryParse(request.OriginalSlotId, out var slotId) || slotId == Guid.Empty ||
            (!request.ValidateOnly && (!Guid.TryParse(request.ViolationId, out var id) || id == Guid.Empty)) ||
            string.IsNullOrWhiteSpace(request.LicensePlate) || string.IsNullOrWhiteSpace(request.MisplacedSlotCode))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thiếu thông tin xử lý đậu sai ô."));

        var result = await _sender.Send(new ReleaseWrongSlotCommand(lotId, slotId, request.MisplacedSlotCode,
            request.LicensePlate, Guid.TryParse(request.ViolationId, out var violationId) ? violationId : Guid.Empty,
            request.ValidateOnly), context.CancellationToken);
        return new ReleaseWrongSlotResponse
        {
            Success = result.Success,
            Message = result.Message,
            MisplacedSlotId = result.MisplacedSlotId?.ToString() ?? string.Empty
        };
    }

    public override async Task<ReleaseSlotResponse> ReleaseSlot(
        ReleaseSlotRequest request,
        ServerCallContext context)
    {
        try
        {
            var targetIdentifier = !string.IsNullOrWhiteSpace(request.SlotId)
                ? request.SlotId.Trim()
                : request.SlotCode.Trim();

            Guid? lotId = Guid.TryParse(request.ParkingLotId, out var parsedLotId) ? parsedLotId : null;

            var updated = await _sender.Send(
                new UpdateSlotStatusCommand(
                    targetIdentifier,
                    SlotStatus.Available,
                    PlateNumber: null,
                    Reason: $"Check-out session {request.BookingId}",
                    LotId: lotId,
                    ExpectedCurrentPlate: string.IsNullOrWhiteSpace(request.LicensePlate) ? null : request.LicensePlate.Trim()),
                context.CancellationToken);

            return new ReleaseSlotResponse
            {
                Success = true,
                Message = $"Đã giải phóng ô đỗ {updated.SlotCode}."
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ReleaseSlot failed for SlotId={SlotId}, SlotCode={SlotCode}", request.SlotId, request.SlotCode);
            return new ReleaseSlotResponse { Success = false, Message = ex.Message };
        }
    }

    /// <summary>
    /// Returns the tariff in force for a lot with its weekly peak schedule (legacy two-window tariffs converted,
    /// multipliers capped) and monthly subscription rate, so Booking and Session bill accurately.
    /// </summary>
    /// <param name="request">Lot id.</param>
    /// <param name="context">gRPC call context.</param>
    /// <returns>The tariff, or <c>found = false</c> for an unknown or inactive lot.</returns>
    public override async Task<GetLotPricingResponse> GetLotPricing(
        GetLotPricingRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId?.Trim(), out var lotId) || lotId == Guid.Empty)
        {
            return new GetLotPricingResponse { Found = false };
        }

        var result = await _sender.Send(new GetLotPricingForGrpcQuery(lotId), context.CancellationToken);
        if (result == null)
        {
            return new GetLotPricingResponse { Found = false };
        }

        return new GetLotPricingResponse
        {
            Found = true,
            HasTariff = result.HasTariff,
            ParkingLotId = result.ParkingLotId.ToString(),
            GraceMinutes = result.Pricing.GraceMinutes,
            RoundingMinutes = result.Pricing.RoundingMinutes,
            FirstBlockMinutes = result.Pricing.FirstBlockMinutes,
            FirstBlockPriceVnd = result.Pricing.FirstBlockPrice,
            HourlyPriceVnd = result.Pricing.HourlyPrice,
            OvernightFeeVnd = result.Pricing.OvernightFee,
            ExtendedBlockMinutes = result.Pricing.ExtendedBlockMinutes,
            ExtendedBlockPriceVnd = result.Pricing.ExtendedBlockPrice,
            OvernightStart = result.Pricing.OvernightStart.ToString("HH:mm"),
            OvernightEnd = result.Pricing.OvernightEnd.ToString("HH:mm"),
            MaxDynamicMultiplier = (double)result.Pricing.MaxDynamicMultiplier,
            MonthlyFeeVnd = result.Pricing.MonthlyFee,
            PeakWindows = { ToPeakWindowMessages(result.Pricing) }
        };
    }

    /// <summary>
    /// Maps the tariff's weekly peak schedule to gRPC messages ("HH:mm" invariant, ISO days, capped multiplier).
    /// </summary>
    /// <param name="pricing">Tariff in force.</param>
    /// <returns>The window messages; empty when the tariff has no peak hours.</returns>
    private static IEnumerable<PeakWindowMessage> ToPeakWindowMessages(PricingTerms pricing) =>
        PeakWindowProjection.ToMessages(pricing).Select(w =>
        {
            var message = new PeakWindowMessage
            {
                Start = w.Start.ToString("HH:mm", CultureInfo.InvariantCulture),
                End = w.End.ToString("HH:mm", CultureInfo.InvariantCulture),
                Multiplier = (double)w.Multiplier
            };
            message.IsoDays.AddRange(w.IsoDays);
            return message;
        });

    /// <summary>
    /// Checks whether the specified staff user is assigned and permitted to operate at the target parking lot,
    /// allowing shift-window bypass only when explicitly requested in Demo/Development environments.
    /// </summary>
    /// <param name="request">Staff user ID and target parking lot ID or code.</param>
    /// <param name="context">gRPC server call context containing optional Demo bypass metadata.</param>
    /// <returns>Assignment authorization result and resolved lot name.</returns>
    public override async Task<CheckStaffLotAssignmentResponse> CheckStaffLotAssignment(
        CheckStaffLotAssignmentRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.StaffUserId, out var staffUserId) || staffUserId == Guid.Empty)
        {
            return new CheckStaffLotAssignmentResponse
            {
                IsAssigned = false,
                Message = ParkingLotMessages.StaffIdInvalid
            };
        }

        var demoBypassRequested = string.Equals(
            context.RequestHeaders.GetValue(DemoShiftBypassContext.GrpcMetadataKey),
            "true",
            StringComparison.OrdinalIgnoreCase);
        var allowShiftBypass = demoBypassRequested
            && _configuration != null
            && _environment != null
            && DemoAccounts.IsEnabled(_configuration[DemoAccounts.EnabledKey], _environment.IsDevelopment());

        var result = await _sender.Send(
            new CheckStaffLotAssignmentForGrpcQuery(staffUserId, request.ParkingLotId, allowShiftBypass),
            context.CancellationToken);

        return new CheckStaffLotAssignmentResponse
        {
            IsAssigned = result.IsAssigned,
            Message = result.Message,
            LotName = result.LotName
        };
    }

    public override async Task<GetActiveStaffAssignmentsResponse> GetActiveStaffAssignments(
        GetActiveStaffAssignmentsRequest request,
        ServerCallContext context)
    {
        var requestedIds = request.StaffUserIds
            .Where(id => Guid.TryParse(id, out _))
            .Select(Guid.Parse)
            .ToHashSet();

        var items = await _sender.Send(new GetActiveStaffAssignmentsForGrpcQuery(requestedIds), context.CancellationToken);
        return ToResponse(items);
    }

    /// <summary>
    /// Lists the staff currently on duty at one lot (used by the Workforce service).
    /// </summary>
    /// <param name="request">The lot id.</param>
    /// <param name="context">The gRPC call context.</param>
    /// <returns>The active assignments of the lot; empty for an unknown lot.</returns>
    public override async Task<GetActiveStaffAssignmentsResponse> ListLotStaffAssignments(
        ListLotStaffAssignmentsRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "parking_lot_id must be a GUID."));
        }

        var items = await _sender.Send(new ListLotStaffAssignmentsForGrpcQuery(lotId), context.CancellationToken);
        return ToResponse(items);
    }

    /// <summary>
    /// Maps assignment items to the gRPC response.
    /// </summary>
    /// <param name="items">The assignment items.</param>
    /// <returns>The gRPC response.</returns>
    private static GetActiveStaffAssignmentsResponse ToResponse(IEnumerable<ActiveStaffAssignmentGrpcItem> items)
    {
        var response = new GetActiveStaffAssignmentsResponse();
        foreach (var item in items)
        {
            response.Assignments.Add(new StaffAssignmentInfo
            {
                AssignmentId = item.AssignmentId.ToString(),
                StaffUserId = item.StaffUserId.ToString(),
                ParkingLotId = item.ParkingLotId.ToString(),
                LotName = item.LotName,
                LotCode = item.LotCode,
                AssignedFrom = item.AssignedFrom.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                LotManagerUserId = item.LotManagerUserId?.ToString() ?? string.Empty
            });
        }

        return response;
    }

    public override async Task<GetBookableSlotResponse> GetBookableSlot(
        GetBookableSlotRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.SlotId, out var slotId))
        {
            return new GetBookableSlotResponse { Found = false, IsBookable = false, Reason = "Mã ô đỗ không hợp lệ." };
        }

        Guid? lotId = Guid.TryParse(request.ParkingLotId, out var parsedLotId) && parsedLotId != Guid.Empty
            ? parsedLotId
            : null;

        var result = await _sender.Send(new GetBookableSlotForGrpcQuery(slotId, lotId), context.CancellationToken);
        return new GetBookableSlotResponse
        {
            Found = result.Found,
            IsBookable = result.IsBookable,
            Reason = result.Reason,
            SlotId = result.SlotId == Guid.Empty ? string.Empty : result.SlotId.ToString(),
            SlotCode = result.SlotCode,
            FloorId = result.FloorId == Guid.Empty ? string.Empty : result.FloorId.ToString(),
            FloorNumber = result.FloorNumber,
            ZoneId = result.ZoneId == Guid.Empty ? string.Empty : result.ZoneId.ToString(),
            VehicleType = result.VehicleType,
            CurrentStatus = result.CurrentStatus,
            ParkingLotId = result.ParkingLotId == Guid.Empty ? string.Empty : result.ParkingLotId.ToString(),
            ParkingLotName = result.ParkingLotName
        };
    }

    public override async Task<GetSlotsOfLotResponse> GetSlotsOfLot(
        GetSlotsOfLotRequest request,
        ServerCallContext context)
    {
        var response = new GetSlotsOfLotResponse();
        if (!Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            return response;
        }

        int? floorFilter = request.FloorNumber > 0 ? request.FloorNumber : null;
        var result = await _sender.Send(new GetSlotsOfLotForGrpcQuery(lotId, floorFilter), context.CancellationToken);
        if (result == null)
        {
            return response;
        }

        response.ParkingLotId = result.ParkingLotId.ToString();
        response.ParkingLotName = result.ParkingLotName;
        foreach (var s in result.Slots)
        {
            response.Slots.Add(new SlotInfoItem
            {
                SlotId = s.SlotId.ToString(),
                SlotCode = s.SlotCode,
                FloorId = s.FloorId.ToString(),
                FloorNumber = s.FloorNumber,
                ZoneId = s.ZoneId.ToString(),
                ZoneName = s.ZoneName,
                SlotType = s.SlotType,
                CurrentStatus = s.CurrentStatus,
                IsActive = s.IsActive
            });
        }

        return response;
    }

    /// <summary>
    /// Places or extends a reservation hold on a parking slot for a specific reservation owner.
    /// </summary>
    /// <param name="request">Hold slot gRPC request carrying slot ID, reservation ID, user ID, plate number, and expiration.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>Hold outcome including slot metadata.</returns>
    public override async Task<HoldSlotResponse> HoldSlot(
        SmartParking.Shared.Grpc.ParkingLot.HoldSlotRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.SlotId, out var slotId))
        {
            return new HoldSlotResponse { Success = false, Message = "Mã ô đỗ không hợp lệ." };
        }

        var userId = Guid.TryParse(request.UserId, out var uid) ? uid : Guid.Empty;
        Guid? reservationId = Guid.TryParse(request.ReservationId, out var rid) && rid != Guid.Empty ? rid : null;
        var reservedUntil = request.ReservedUntilUnixSeconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(request.ReservedUntilUnixSeconds).UtcDateTime
            : DateTime.UtcNow.AddMinutes(15);

        var result = await _sender.Send(
            new HoldSlotCommand(slotId, userId, request.PlateNumber, reservedUntil, reservationId),
            context.CancellationToken);

        return new HoldSlotResponse
        {
            Success = result.Success,
            Message = result.Message,
            SlotCode = result.SlotCode,
            FloorId = result.FloorId == Guid.Empty ? string.Empty : result.FloorId.ToString(),
            ZoneId = result.ZoneId == Guid.Empty ? string.Empty : result.ZoneId.ToString()
        };
    }

    /// <summary>
    /// Releases a reservation hold on a slot only when the hold is still owned by the requesting reservation or plate.
    /// </summary>
    /// <param name="request">Release hold gRPC request carrying slot ID, reservation ID, and optional expected plate.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>Release outcome response.</returns>
    public override async Task<ReleaseSlotHoldResponse> ReleaseSlotHold(
        ReleaseSlotHoldRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.SlotId, out var slotId))
        {
            return new ReleaseSlotHoldResponse { Success = false, Message = "Mã ô đỗ không hợp lệ." };
        }

        Guid? reservationId = Guid.TryParse(request.ReservationId, out var rid) && rid != Guid.Empty ? rid : null;
        var result = await _sender.Send(
            new ReleaseSlotHoldCommand(
                slotId,
                string.IsNullOrWhiteSpace(request.PlateNumber) ? null : request.PlateNumber,
                reservationId),
            context.CancellationToken);

        return new ReleaseSlotHoldResponse { Success = result.Success, Message = result.Message };
    }

    /// <summary>
    /// Tells whether a customer accepted the parking policy in force at a lot (used by Booking before a reservation).
    /// </summary>
    /// <param name="request">The user id and lot id.</param>
    /// <param name="context">The gRPC call context.</param>
    /// <returns>The acceptance state and the id of the version in force.</returns>
    /// <exception cref="RpcException">InvalidArgument for a malformed id, NotFound for an unknown or deactivated lot.</exception>
    public override async Task<HasAcceptedLotPolicyResponse> HasAcceptedLotPolicy(
        HasAcceptedLotPolicyRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId) || userId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "user_id must be a GUID."));
        }

        if (!Guid.TryParse(request.LotId, out var lotId) || lotId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "lot_id must be a GUID."));
        }

        var result = await _sender.Send(new HasAcceptedLotPolicyQuery(userId, lotId), context.CancellationToken);
        if (result == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Parking lot '{request.LotId}' not found."));
        }

        return new HasAcceptedLotPolicyResponse
        {
            Accepted = result.Accepted,
            PolicyVersionId = result.PolicyVersionId.ToString()
        };
    }

    /// <summary>
    /// Receives a best-effort revenue mutation notice from Payment Service and broadcasts a dashboard refresh signal via SignalR.
    /// </summary>
    /// <param name="request">Notification request containing parking lot ID and mutation reason.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns><see cref="NotifyLotRevenueChangedResponse"/> indicating whether a valid notification was dispatched.</returns>
    public override async Task<NotifyLotRevenueChangedResponse> NotifyLotRevenueChanged(
        NotifyLotRevenueChangedRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId?.Trim(), out var lotId) || lotId == Guid.Empty || _notifier == null)
        {
            return new NotifyLotRevenueChangedResponse { Notified = false };
        }

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "revenue" : request.Reason.Trim();
        await _notifier.NotifyDashboardUpdatedAsync(lotId, reason, context.CancellationToken);
        return new NotifyLotRevenueChangedResponse { Notified = true };
    }

    /// <summary>
    /// Validates a misplaced slot and places an internal penalty hold on an available penalty-zone slot.
    /// </summary>
    /// <param name="request">Lot ID, misplaced slot code, and license plate.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns><see cref="AssignPenaltySlotResponse"/> with the held penalty slot details.</returns>
    public override async Task<AssignPenaltySlotResponse> AssignPenaltySlot(
        AssignPenaltySlotRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId?.Trim(), out var lotId) || lotId == Guid.Empty)
        {
            return new AssignPenaltySlotResponse { Success = false, Message = "Mã bãi đỗ không hợp lệ." };
        }

        var result = await _sender.Send(
            new AssignPenaltySlotForGrpcCommand(lotId, request.MisplacedSlotCode ?? string.Empty, request.LicensePlate ?? string.Empty),
            context.CancellationToken);

        return new AssignPenaltySlotResponse
        {
            Success = result.Success,
            Message = result.Message,
            MisplacedSlotId = result.MisplacedSlotId?.ToString() ?? string.Empty,
            MisplacedSlotCode = result.MisplacedSlotCode ?? string.Empty,
            TargetPenaltySlotId = result.TargetPenaltySlotId?.ToString() ?? string.Empty,
            TargetPenaltySlotCode = result.TargetPenaltySlotCode ?? string.Empty
        };
    }

    /// <summary>
    /// Marks the assigned penalty-zone slot as occupied and releases the original slot when still occupied by the same plate.
    /// </summary>
    /// <param name="request">Relocation identifiers and license plate.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns><see cref="CompleteRelocationResponse"/> indicating completion status.</returns>
    public override async Task<CompleteRelocationResponse> CompleteRelocation(
        CompleteRelocationRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId?.Trim(), out var lotId) ||
            !Guid.TryParse(request.TargetPenaltySlotId?.Trim(), out var targetPenaltySlotId))
        {
            return new CompleteRelocationResponse { Success = false, Message = "Thông tin ô phạt hoặc bãi đỗ không hợp lệ." };
        }

        Guid.TryParse(request.OriginalSlotId?.Trim(), out var originalSlotId);
        Guid.TryParse(request.MisplacedSlotId?.Trim(), out var misplacedSlotId);
        Guid.TryParse(request.SessionId?.Trim(), out var sessionId);

        var result = await _sender.Send(
            new CompleteRelocationForGrpcCommand(
                lotId,
                originalSlotId,
                targetPenaltySlotId,
                misplacedSlotId,
                request.LicensePlate ?? string.Empty,
                sessionId),
            context.CancellationToken);

        return new CompleteRelocationResponse
        {
            Success = result.Success,
            Message = result.Message
        };
    }

    /// <summary>
    /// Releases an internal penalty hold back to available when a wrong-slot report is cancelled or rolled back.
    /// </summary>
    /// <param name="request">Parking lot ID and target penalty slot ID.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns><see cref="ReleasePenaltyHoldResponse"/> indicating release status.</returns>
    public override async Task<ReleasePenaltyHoldResponse> ReleasePenaltyHold(
        ReleasePenaltyHoldRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId?.Trim(), out var lotId) ||
            !Guid.TryParse(request.TargetPenaltySlotId?.Trim(), out var targetPenaltySlotId))
        {
            return new ReleasePenaltyHoldResponse { Success = false, Message = "Thông tin ô phạt không hợp lệ." };
        }

        var result = await _sender.Send(
            new ReleasePenaltyHoldForGrpcCommand(lotId, targetPenaltySlotId),
            context.CancellationToken);

        return new ReleasePenaltyHoldResponse
        {
            Success = result.Success,
            Message = result.Message
        };
    }
}
