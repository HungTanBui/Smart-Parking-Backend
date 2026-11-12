using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Pricing;
using SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Parking.API.Grpc;

public class ParkingLotGrpcService : ParkingLotGrpc.ParkingLotGrpcBase
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly ILotPricingRepository _pricingRepository;
    private readonly IStaffAssignmentRepository _staffAssignmentRepository;
    private readonly IReservationRepository? _reservationRepository;
    private readonly ISender _sender;
    private readonly IHubContext<ParkingHub, IParkingHubClient> _hubContext;
    private readonly ILogger<ParkingLotGrpcService> _logger;

    public ParkingLotGrpcService(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        ILotPricingRepository pricingRepository,
        IStaffAssignmentRepository staffAssignmentRepository,
        ISender sender,
        IHubContext<ParkingHub, IParkingHubClient> hubContext,
        ILogger<ParkingLotGrpcService> logger,
        IReservationRepository? reservationRepository = null)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _pricingRepository = pricingRepository;
        _staffAssignmentRepository = staffAssignmentRepository;
        _sender = sender;
        _hubContext = hubContext;
        _logger = logger;
        _reservationRepository = reservationRepository;
    }

    /// <summary>
    /// Handles gRPC request to retrieve parking lot information by ID or code.
    /// </summary>
    /// <param name="request">The gRPC request containing ParkingLotId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A response containing parking lot details and slot availability counts.</returns>
    public override async Task<GetParkingLotByIdResponse> GetParkingLotById(
        GetParkingLotByIdRequest request,
        ServerCallContext context)
    {
        var lot = await ResolveLotAsync(request.ParkingLotId, context.CancellationToken);
        if (lot == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Parking lot '{request.ParkingLotId}' not found."));
        }

        var totalSlots = await _slotRepository.CountByLotAsync(lot.Id, context.CancellationToken);
        var availableSlots = await _slotRepository.GetCountByStatusAsync(lot.Id, SlotStatus.Available, context.CancellationToken);

        return new GetParkingLotByIdResponse
        {
            ParkingLotId = lot.Id.ToString(),
            Name = lot.Name,
            Address = lot.Address,
            TotalSlots = totalSlots,
            AvailableSlots = availableSlots,
            IsActive = lot.IsActive,
            ManagerUserId = lot.ManagerId?.ToString() ?? string.Empty
        };
    }

    /// <summary>
    /// Checks the availability of parking slots and resolves current pricing terms for a parking lot.
    /// </summary>
    /// <param name="request">The gRPC request containing ParkingLotId and optional PreferredSlotCode.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A response indicating availability, chosen slot details, and applicable pricing rules.</returns>
    public override async Task<CheckSlotAvailabilityResponse> CheckSlotAvailability(
        CheckSlotAvailabilityRequest request,
        ServerCallContext context)
    {
        var lot = await ResolveLotAsync(request.ParkingLotId, context.CancellationToken);
        if (lot == null)
        {
            return new CheckSlotAvailabilityResponse { IsAvailable = false };
        }

        var slots = (await _slotRepository.GetSlotsByLotAsync(lot.Id, context.CancellationToken)).ToList();
        var availableSlot = !string.IsNullOrWhiteSpace(request.PreferredSlotCode)
            ? slots.FirstOrDefault(s =>
                s.SlotCode.Equals(request.PreferredSlotCode.Trim(), StringComparison.OrdinalIgnoreCase) &&
                s.Status == SlotStatus.Available)
            : slots.FirstOrDefault(s => s.Status == SlotStatus.Available);

        if (availableSlot == null && !string.IsNullOrWhiteSpace(request.PreferredSlotCode))
        {
            availableSlot = slots.FirstOrDefault(s => s.Status == SlotStatus.Available);
        }

        var pricing = await GetEffectivePricingAsync(lot.Id, context.CancellationToken);

        if (availableSlot == null)
        {
            return new CheckSlotAvailabilityResponse
            {
                IsAvailable = false,
                ParkingLotId = lot.Id.ToString(),
                GraceMinutes = pricing.GraceMinutes,
                RoundingMinutes = pricing.RoundingMinutes,
                FirstBlockMinutes = pricing.FirstBlockMinutes,
                FirstBlockPriceVnd = pricing.FirstBlockPrice,
                HourlyPriceVnd = pricing.HourlyPrice,
                OvernightFeeVnd = pricing.OvernightFee,
                ExtendedBlockMinutes = pricing.ExtendedBlockMinutes,
                ExtendedBlockPriceVnd = pricing.ExtendedBlockPrice,
                OvernightStart = pricing.OvernightStart.ToString("HH:mm"),
                OvernightEnd = pricing.OvernightEnd.ToString("HH:mm")
            };
        }

        return new CheckSlotAvailabilityResponse
        {
            IsAvailable = true,
            SlotId = availableSlot.Id.ToString(),
            Floor = availableSlot.Floor?.FloorNumber ?? 0,
            SlotNumber = availableSlot.SlotCode,
            ParkingLotId = lot.Id.ToString(),
            GraceMinutes = pricing.GraceMinutes,
            RoundingMinutes = pricing.RoundingMinutes,
            FirstBlockMinutes = pricing.FirstBlockMinutes,
            FirstBlockPriceVnd = pricing.FirstBlockPrice,
            HourlyPriceVnd = pricing.HourlyPrice,
            OvernightFeeVnd = pricing.OvernightFee,
            ExtendedBlockMinutes = pricing.ExtendedBlockMinutes,
            ExtendedBlockPriceVnd = pricing.ExtendedBlockPrice,
            OvernightStart = pricing.OvernightStart.ToString("HH:mm"),
            OvernightEnd = pricing.OvernightEnd.ToString("HH:mm")
        };
    }

    /// <summary>
    /// Reserves a parking slot for a customer booking.
    /// </summary>
    /// <param name="request">The gRPC request containing SlotId and BookingId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A response indicating success or failure of slot reservation.</returns>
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

            await BroadcastSlotChangedAsync(updated);

            return new ReserveSlotResponse
            {
                Success = true,
                Message = $"Đã giữ chỗ ô {updated.SlotCode}."
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ReserveSlot failed for SlotId={SlotId}", request.SlotId);
            return new ReserveSlotResponse
            {
                Success = false,
                Message = ex.Message
            };
        }
    }

    /// <summary>
    /// Marks a parking slot as occupied upon vehicle check-in and returns effective pricing terms.
    /// </summary>
    /// <param name="request">The gRPC request containing ParkingLotId, SessionId, LicensePlate, and optional SlotCode.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A response containing the occupied slot details and parking fee calculation terms.</returns>
    public override async Task<OccupySlotResponse> OccupySlot(
        OccupySlotRequest request,
        ServerCallContext context)
    {
        try
        {
            var lot = await ResolveLotAsync(request.ParkingLotId, context.CancellationToken);
            Guid? lotId = lot?.Id;

            var slotCodeToUse = request.SlotCode?.Trim();
            if (string.IsNullOrWhiteSpace(slotCodeToUse) && lot != null)
            {
                var slots = await _slotRepository.GetSlotsByLotAsync(lot.Id, context.CancellationToken);
                slotCodeToUse = slots.FirstOrDefault(s => s.Status == SlotStatus.Available)?.SlotCode;
            }

            if (string.IsNullOrWhiteSpace(slotCodeToUse))
            {
                return new OccupySlotResponse
                {
                    Success = false,
                    Message = "Không tìm thấy ô đỗ trống khả dụng trong bãi."
                };
            }

            var effectiveLotId = lot?.Id ?? Guid.Empty;
            var pricing = await GetEffectivePricingAsync(effectiveLotId, context.CancellationToken);
            var dynamicPricing = await EvaluateDynamicPricingAsync(
                effectiveLotId, lot?.OccupancySurgeActive ?? false, slotCodeToUse, pricing, request.SessionId, context.CancellationToken);

            var updated = await _sender.Send(
                new UpdateSlotStatusCommand(
                    slotCodeToUse,
                    SlotStatus.Occupied,
                    PlateNumber: request.LicensePlate,
                    Reason: $"Check-in session {request.SessionId}",
                    LotId: lotId),
                context.CancellationToken);

            await BroadcastSlotChangedAsync(updated);

            return new OccupySlotResponse
            {
                Success = true,
                Message = $"Đã xếp xe {request.LicensePlate} vào ô {updated.SlotCode}.",
                SlotId = updated.Id.ToString(),
                SlotCode = updated.SlotCode,
                ParkingLotId = effectiveLotId.ToString(),
                GraceMinutes = pricing.GraceMinutes,
                RoundingMinutes = pricing.RoundingMinutes,
                FirstBlockMinutes = pricing.FirstBlockMinutes,
                FirstBlockPriceVnd = pricing.FirstBlockPrice,
                HourlyPriceVnd = pricing.HourlyPrice,
                OvernightFeeVnd = pricing.OvernightFee,
                ExtendedBlockMinutes = pricing.ExtendedBlockMinutes,
                ExtendedBlockPriceVnd = pricing.ExtendedBlockPrice,
                OvernightStart = pricing.OvernightStart.ToString("HH:mm"),
                OvernightEnd = pricing.OvernightEnd.ToString("HH:mm"),
                DynamicMultiplier = (double)dynamicPricing.Multiplier,
                DynamicPricingReason = dynamicPricing.Reason.ToString()
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OccupySlot failed for SlotCode={SlotCode}, Plate={Plate}", request.SlotCode, request.LicensePlate);
            return new OccupySlotResponse
            {
                Success = false,
                Message = ex.Message
            };
        }
    }

    /// <summary>
    /// Releases an occupied or reserved parking slot when a vehicle checks out.
    /// </summary>
    /// <param name="request">The gRPC request containing SlotId or SlotCode and BookingId/SessionId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A response indicating whether the slot was released successfully.</returns>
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
                    LotId: lotId),
                context.CancellationToken);

            await BroadcastSlotChangedAsync(updated);

            return new ReleaseSlotResponse
            {
                Success = true,
                Message = $"Đã giải phóng ô đỗ {updated.SlotCode}."
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ReleaseSlot failed for SlotId={SlotId}, SlotCode={SlotCode}", request.SlotId, request.SlotCode);
            return new ReleaseSlotResponse
            {
                Success = false,
                Message = ex.Message
            };
        }
    }

    /// <summary>
    /// Returns the tariff in force for an active lot so Session can estimate a fee without picking a slot. A lot
    /// without any tariff version gets the default tariff, the same one check-in would lock.
    /// </summary>
    /// <param name="request">The gRPC request containing the lot id (Guid only; codes and the default lot are not used).</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>The tariff fields, or <c>Found = false</c> when the lot does not exist or is not active.</returns>
    public override async Task<GetLotPricingResponse> GetLotPricing(
        GetLotPricingRequest request,
        ServerCallContext context)
    {
        // An estimate must never fall back to another lot, unlike ResolveLotAsync
        if (!Guid.TryParse(request.ParkingLotId?.Trim(), out var lotId) || lotId == Guid.Empty)
        {
            return new GetLotPricingResponse { Found = false };
        }

        // Read-only lookup without floors and zones: only the lot state and its tariff matter here
        var lot = await _lotRepository.GetSummaryAsync(lotId, context.CancellationToken);
        if (lot == null || !lot.IsActive)
        {
            return new GetLotPricingResponse { Found = false };
        }

        var policy = await _pricingRepository.GetEffectiveAsync(lot.Id, DateTime.UtcNow, context.CancellationToken);
        var pricing = policy?.Terms ?? PricingTerms.Default;

        return new GetLotPricingResponse
        {
            Found = true,
            HasTariff = policy != null,
            ParkingLotId = lot.Id.ToString(),
            GraceMinutes = pricing.GraceMinutes,
            RoundingMinutes = pricing.RoundingMinutes,
            FirstBlockMinutes = pricing.FirstBlockMinutes,
            FirstBlockPriceVnd = pricing.FirstBlockPrice,
            HourlyPriceVnd = pricing.HourlyPrice,
            OvernightFeeVnd = pricing.OvernightFee,
            ExtendedBlockMinutes = pricing.ExtendedBlockMinutes,
            ExtendedBlockPriceVnd = pricing.ExtendedBlockPrice,
            OvernightStart = pricing.OvernightStart.ToString("HH:mm"),
            OvernightEnd = pricing.OvernightEnd.ToString("HH:mm"),
            MaxDynamicMultiplier = (double)pricing.MaxDynamicMultiplier
        };
    }

    /// <summary>
    /// Resolves a parking lot entity by its ID, code, or falls back to the default lot.
    /// </summary>
    /// <param name="lotIdOrCode">The lot ID (Guid) or lot code string.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The resolved <see cref="Domain.Entities.ParkingLot"/> or null if none exist.</returns>
    private async Task<Domain.Entities.ParkingLot?> ResolveLotAsync(string? lotIdOrCode, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(lotIdOrCode))
        {
            if (Guid.TryParse(lotIdOrCode.Trim(), out var lotGuid))
            {
                var lot = await _lotRepository.GetByIdAsync(lotGuid, cancellationToken);
                return lot ?? await _lotRepository.GetSummaryAsync(lotGuid, cancellationToken);
            }

            return await _lotRepository.GetByCodeAsync(lotIdOrCode.Trim(), cancellationToken);
        }

        var allLots = await _lotRepository.GetAllAsync(cancellationToken);
        return allLots.FirstOrDefault();
    }

    /// <summary>
    /// Decides the dynamic price multiplier for a car entering now (SRS 3.5.2: peak hours, or the lot nearly full with
    /// hysteresis) and logs it so the fee can be explained later. A car taking the slot booked for it keeps ×1.0: its
    /// price was locked when the booking was confirmed (FR-PAY-004). Never blocks the check-in: on any failure the
    /// normal price applies.
    /// </summary>
    /// <param name="lotId">Lot the car enters; <see cref="Guid.Empty"/> when unknown.</param>
    /// <param name="wasNearlyFull">Nearly-full state stored for the lot.</param>
    /// <param name="slotCode">Slot the car is about to take.</param>
    /// <param name="pricing">Tariff in force for the lot.</param>
    /// <param name="sessionId">Session being checked in (for the log).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The multiplier and the rule that triggered it.</returns>
    private async Task<DynamicPricingDecision> EvaluateDynamicPricingAsync(
        Guid lotId, bool wasNearlyFull, string slotCode, PricingTerms pricing, string? sessionId, CancellationToken cancellationToken)
    {
        if (lotId == Guid.Empty)
        {
            return DynamicPricingDecision.Standard;
        }

        try
        {
            var target = await _slotRepository.GetByCodeInLotAsync(lotId, slotCode, cancellationToken);
            if (target?.Status == SlotStatus.Reserved && target.ReservedByUserId.HasValue)
            {
                _logger.LogInformation(
                    "Dynamic pricing for session {SessionId} in lot {LotId}: x1.0 (booked slot {SlotCode}, price locked at booking)",
                    sessionId, lotId, slotCode);
                return DynamicPricingDecision.Standard;
            }

            // Counted before this car takes its slot, so the car that fills the lot is not charged for it
            var counts = (await _slotRepository.GetStatusCountsByLotsAsync([lotId], cancellationToken))?.GetValueOrDefault(lotId)
                ?? LotSlotCounts.Empty;
            var nearlyFull = await new OccupancySurgeTracker(_lotRepository, _slotRepository, _pricingRepository)
                .RefreshAsync(lotId, wasNearlyFull, pricing, counts, cancellationToken);

            var decision = DynamicPricingPolicy.Evaluate(pricing, DateTime.UtcNow, nearlyFull);
            _logger.LogInformation(
                "Dynamic pricing for session {SessionId} in lot {LotId}: x{Multiplier} ({Reason})",
                sessionId, lotId, decision.Multiplier, decision.Reason);
            return decision;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Dynamic pricing failed for lot {LotId}; the normal price applies.", lotId);
            return DynamicPricingDecision.Standard;
        }
    }

    /// <summary>
    /// Resolves the currently effective pricing terms for a parking lot.
    /// </summary>
    /// <param name="lotId">The unique identifier of the parking lot.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The effective <see cref="PricingTerms"/> for the lot.</returns>
    private async Task<PricingTerms> GetEffectivePricingAsync(Guid lotId, CancellationToken cancellationToken)
    {
        if (lotId == Guid.Empty)
        {
            return PricingTerms.Default;
        }

        var policy = await _pricingRepository.GetEffectiveAsync(lotId, DateTime.UtcNow, cancellationToken);
        return policy?.Terms ?? PricingTerms.Default;
    }

    /// <summary>
    /// Broadcasts real-time slot state changes to connected SignalR clients (floor group and all-lots channel).
    /// </summary>
    /// <param name="updatedSlot">The updated parking slot DTO.</param>
    /// <returns>A task representing the asynchronous broadcast operation.</returns>
    private async Task BroadcastSlotChangedAsync(Application.DTOs.ParkingSlotDto updatedSlot)
    {
        await _hubContext.Clients.Group($"floor_{updatedSlot.FloorId}")
            .SlotStatusChanged(updatedSlot);

        await _hubContext.Clients.All
            .SlotStatusChanged(updatedSlot);
    }

    /// <summary>
    /// Checks whether a staff user is actively assigned to operate at a specific parking lot.
    /// </summary>
    /// <param name="request">The gRPC request containing StaffUserId and ParkingLotId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A response indicating whether the staff member is assigned to the specified lot.</returns>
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

        var lot = await ResolveLotAsync(request.ParkingLotId, context.CancellationToken);
        if (lot == null)
        {
            return new CheckStaffLotAssignmentResponse
            {
                IsAssigned = false,
                Message = ParkingLotMessages.LotNotFound
            };
        }

        var assignments = await _staffAssignmentRepository.GetActiveAssignmentsByStaffIdAsync(staffUserId, context.CancellationToken);
        var match = assignments.FirstOrDefault(a => a.ParkingLotId == lot.Id);

        if (match != null)
        {
            return new CheckStaffLotAssignmentResponse
            {
                IsAssigned = true,
                Message = ParkingLotMessages.StaffAssignedToLot,
                LotName = lot.Name
            };
        }

        return new CheckStaffLotAssignmentResponse
        {
            IsAssigned = false,
            Message = string.Format(ParkingLotMessages.StaffNotAssignedToLot, lot.Name, lot.Code),
            LotName = lot.Name
        };
    }

    /// <summary>
    /// Retrieves active staff assignments for the specified staff users (or all active if empty).
    /// </summary>
    /// <param name="request">The gRPC request containing target staff user IDs.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A response containing active staff assignment info items.</returns>
    public override async Task<GetActiveStaffAssignmentsResponse> GetActiveStaffAssignments(
        GetActiveStaffAssignmentsRequest request,
        ServerCallContext context)
    {
        var assignments = await _staffAssignmentRepository.GetAllAssignmentsAsync(
            parkingLotId: null,
            staffUserId: null,
            activeOnly: true,
            ct: context.CancellationToken);

        var response = new GetActiveStaffAssignmentsResponse();

        var requestedIds = request.StaffUserIds
            .Where(id => Guid.TryParse(id, out _))
            .Select(Guid.Parse)
            .ToHashSet();

        foreach (var a in assignments)
        {
            if (requestedIds.Count > 0 && !requestedIds.Contains(a.StaffUserId))
            {
                continue;
            }

            response.Assignments.Add(new StaffAssignmentInfo
            {
                AssignmentId = a.Id.ToString(),
                StaffUserId = a.StaffUserId.ToString(),
                ParkingLotId = a.ParkingLotId.ToString(),
                LotName = a.ParkingLot?.Name ?? string.Empty,
                LotCode = a.ParkingLot?.Code ?? string.Empty,
                AssignedFrom = a.AssignedFrom.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                LotManagerUserId = a.ParkingLot?.ManagerId?.ToString() ?? string.Empty
            });
        }

        return response;
    }

    /// <summary>
    /// Retrieves a reservation by GUID ID via gRPC for payment and verification workflows.
    /// </summary>
    public override async Task<GetReservationResponse> GetReservationById(
        GetReservationRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ReservationId, out var reservationId))
        {
            return new GetReservationResponse { Exists = false };
        }

        try
        {
            var repo = _reservationRepository ?? context.GetHttpContext().RequestServices.GetService<IReservationRepository>();
            if (repo == null)
            {
                return new GetReservationResponse { Exists = false };
            }

            var entity = await repo.GetByIdAsync(reservationId, context.CancellationToken);
            if (entity == null)
            {
                return new GetReservationResponse { Exists = false };
            }

            var now = DateTime.UtcNow;
            return new GetReservationResponse
            {
                Exists = true,
                ReservationId = entity.Id.ToString(),
                ReservationCode = entity.ReservationCode,
                UserId = entity.UserId.ToString(),
                ParkingLotId = entity.ParkingLotId.ToString(),
                SlotId = entity.SlotId.ToString(),
                SlotCode = entity.SlotCode,
                PlateNumber = entity.PlateNumber,
                Status = entity.Status.ToString(),
                TotalAmount = entity.TotalAmount,
                IsHoldExpired = entity.IsHoldExpired(now),
                HoldExpiresAt = entity.HoldExpiresAt.ToString("o")
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "GetReservationById failed for ReservationId={ReservationId}", request.ReservationId);
            return new GetReservationResponse { Exists = false };
        }
    }

    /// <summary>
    /// Confirms a pending reservation and extends slot hold until EndTime via gRPC.
    /// </summary>
    public override async Task<ConfirmReservationResponse> ConfirmReservation(
        ConfirmReservationRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ReservationId, out var reservationId))
        {
            return new ConfirmReservationResponse { Success = false, Message = "Mã đặt chỗ không hợp lệ." };
        }

        try
        {
            var command = new ConfirmReservationCommand(reservationId);
            var result = await _sender.Send(command, context.CancellationToken);

            var slot = await _slotRepository.GetByIdAsync(result.SlotId, context.CancellationToken);
            if (slot != null)
            {
                var slotDto = ParkingSlotDto.From(slot);
                await _hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slotDto);
                await _hubContext.Clients.All.SlotStatusChanged(slotDto);
            }

            return new ConfirmReservationResponse { Success = true, Message = "Xác nhận đặt chỗ thành công." };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to confirm reservation {ReservationId} via gRPC.", request.ReservationId);
            return new ConfirmReservationResponse { Success = false, Message = ex.Message };
        }
    }

    /// <summary>
    /// Checks if a slot is bookable (active, floor not maintenance, lot active, status available) and returns its details.
    /// </summary>
    /// <param name="request">The request containing slot_id and optional parking_lot_id.</param>
    /// <param name="context">The server call context.</param>
    /// <returns>Slot booking validation details.</returns>
    public override async Task<GetBookableSlotResponse> GetBookableSlot(
        GetBookableSlotRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.SlotId, out var slotId))
        {
            return new GetBookableSlotResponse { Found = false, IsBookable = false, Reason = "Mã ô đỗ không hợp lệ." };
        }

        var slot = await _slotRepository.GetByIdAsync(slotId, context.CancellationToken);
        if (slot == null)
        {
            return new GetBookableSlotResponse { Found = false, IsBookable = false, Reason = "Không tìm thấy ô đỗ." };
        }

        if (Guid.TryParse(request.ParkingLotId, out var lotId) && lotId != Guid.Empty && slot.ParkingLotId != lotId)
        {
            return new GetBookableSlotResponse { Found = true, IsBookable = false, Reason = "Ô đỗ không thuộc bãi đỗ xe đã chọn." };
        }

        var lot = await _lotRepository.GetByIdAsync(slot.ParkingLotId, context.CancellationToken);
        var lotName = lot?.Name ?? string.Empty;

        if (!slot.IsActive)
        {
            return new GetBookableSlotResponse { Found = true, IsBookable = false, Reason = "Ô đỗ hiện đang ngưng hoạt động." };
        }

        if (slot.Floor?.Status == FloorStatus.Maintenance)
        {
            return new GetBookableSlotResponse { Found = true, IsBookable = false, Reason = "Tầng chứa ô đỗ đang trong trạng thái bảo trì." };
        }

        var now = DateTime.UtcNow;
        var isSlotCurrentlyHeld = slot.Status == SlotStatus.Reserved && slot.ReservedUntil.HasValue && slot.ReservedUntil.Value > now;
        var isBookable = slot.Status == SlotStatus.Available || (!isSlotCurrentlyHeld && slot.Status == SlotStatus.Reserved);

        return new GetBookableSlotResponse
        {
            Found = true,
            IsBookable = isBookable,
            SlotId = slot.Id.ToString(),
            SlotCode = slot.SlotCode,
            FloorId = slot.FloorId.ToString(),
            FloorNumber = slot.Floor?.FloorNumber ?? 0,
            ZoneId = slot.ZoneId.ToString(),
            VehicleType = slot.SlotType.ToString(),
            CurrentStatus = slot.Status.ToString(),
            ParkingLotId = slot.ParkingLotId.ToString(),
            ParkingLotName = lotName,
            Reason = isBookable ? string.Empty : "Ô đỗ hiện không ở trạng thái sẵn sàng."
        };
    }

    /// <summary>
    /// Retrieves all active slots for a given parking lot (and optional floor) for availability calculation.
    /// </summary>
    /// <param name="request">The request containing parking_lot_id and optional floor_number.</param>
    /// <param name="context">The server call context.</param>
    /// <returns>List of slot information items.</returns>
    public override async Task<GetSlotsOfLotResponse> GetSlotsOfLot(
        GetSlotsOfLotRequest request,
        ServerCallContext context)
    {
        var response = new GetSlotsOfLotResponse();
        if (!Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            return response;
        }

        var lot = await _lotRepository.GetByIdAsync(lotId, context.CancellationToken);
        if (lot == null)
        {
            return response;
        }

        response.ParkingLotId = lot.Id.ToString();
        response.ParkingLotName = lot.Name;

        int? floorFilter = request.FloorNumber > 0 ? request.FloorNumber : null;
        var slots = await _slotRepository.GetSlotsOfLotAsync(lotId, floorFilter, context.CancellationToken);
        foreach (var s in slots)
        {
            response.Slots.Add(new SlotInfoItem
            {
                SlotId = s.Id.ToString(),
                SlotCode = s.SlotCode,
                FloorId = s.FloorId.ToString(),
                FloorNumber = s.Floor?.FloorNumber ?? 0,
                ZoneId = s.ZoneId.ToString(),
                ZoneName = s.Zone?.ZoneName ?? string.Empty,
                SlotType = s.SlotType.ToString(),
                CurrentStatus = s.Status.ToString(),
                IsActive = s.IsActive
            });
        }

        return response;
    }

    /// <summary>
    /// Temporarily marks a slot as Reserved for a reservation hold, broadcasting SignalR realtime.
    /// </summary>
    /// <param name="request">The hold request.</param>
    /// <param name="context">The server call context.</param>
    /// <returns>The hold outcome and slot metadata.</returns>
    public override async Task<HoldSlotResponse> HoldSlot(
        SmartParking.Shared.Grpc.ParkingLot.HoldSlotRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.SlotId, out var slotId))
        {
            return new HoldSlotResponse { Success = false, Message = "Mã ô đỗ không hợp lệ." };
        }

        var slot = await _slotRepository.GetByIdAsync(slotId, context.CancellationToken);
        if (slot == null)
        {
            return new HoldSlotResponse { Success = false, Message = "Không tìm thấy ô đỗ." };
        }

        var userId = Guid.TryParse(request.UserId, out var uid) ? uid : Guid.Empty;
        var reservedUntil = request.ReservedUntilUnixSeconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(request.ReservedUntilUnixSeconds).UtcDateTime
            : DateTime.UtcNow.AddMinutes(15);

        // Idempotency: if already reserved for this user / hold, treat as success
        if (slot.Status == SlotStatus.Reserved && slot.ReservedByUserId == userId && slot.ReservedUntil >= reservedUntil.AddSeconds(-30))
        {
            return new HoldSlotResponse
            {
                Success = true,
                Message = "Ô đỗ đã được giữ trước đó.",
                SlotCode = slot.SlotCode,
                FloorId = slot.FloorId.ToString(),
                ZoneId = slot.ZoneId.ToString()
            };
        }

        var now = DateTime.UtcNow;
        var isSlotCurrentlyHeld = slot.Status == SlotStatus.Reserved && slot.ReservedUntil.HasValue && slot.ReservedUntil.Value > now;
        if (slot.Status is SlotStatus.Occupied or SlotStatus.Maintenance || isSlotCurrentlyHeld)
        {
            return new HoldSlotResponse { Success = false, Message = "Ô đỗ hiện đang bận hoặc đang được giữ bởi người khác." };
        }

        slot.MarkAsReserved(userId, request.PlateNumber, reservedUntil);
        await _slotRepository.UpdateAsync(slot, context.CancellationToken);

        var dto = ParkingSlotDto.From(slot);
        await BroadcastSlotChangedAsync(dto);

        return new HoldSlotResponse
        {
            Success = true,
            Message = "Giữ ô đỗ thành công.",
            SlotCode = slot.SlotCode,
            FloorId = slot.FloorId.ToString(),
            ZoneId = slot.ZoneId.ToString()
        };
    }

    /// <summary>
    /// Releases a slot hold back to Available, broadcasting SignalR realtime.
    /// </summary>
    /// <param name="request">The release request.</param>
    /// <param name="context">The server call context.</param>
    /// <returns>The release outcome.</returns>
    public override async Task<ReleaseSlotHoldResponse> ReleaseSlotHold(
        ReleaseSlotHoldRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.SlotId, out var slotId))
        {
            return new ReleaseSlotHoldResponse { Success = false, Message = "Mã ô đỗ không hợp lệ." };
        }

        var slot = await _slotRepository.GetByIdAsync(slotId, context.CancellationToken);
        if (slot == null)
        {
            return new ReleaseSlotHoldResponse { Success = false, Message = "Không tìm thấy ô đỗ." };
        }

        // Idempotency: if already available, success
        if (slot.Status == SlotStatus.Available)
        {
            return new ReleaseSlotHoldResponse { Success = true, Message = "Ô đỗ đã ở trạng thái trống." };
        }

        // Only release if it was in Reserved status (not Occupied by a vehicle)
        if (slot.Status == SlotStatus.Reserved)
        {
            slot.MarkAsAvailable();
            await _slotRepository.UpdateAsync(slot, context.CancellationToken);

            var dto = ParkingSlotDto.From(slot);
            await BroadcastSlotChangedAsync(dto);
        }

        return new ReleaseSlotHoldResponse { Success = true, Message = "Đã giải phóng ô đỗ." };
    }
}
