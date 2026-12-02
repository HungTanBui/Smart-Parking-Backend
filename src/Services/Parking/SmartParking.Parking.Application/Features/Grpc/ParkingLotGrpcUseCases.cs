using SmartParking.Parking.Application.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Pricing;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.Grpc;

internal static class ParkingLotGrpcHelpers
{
    /// <summary>
    /// Resolves a parking lot by ID, code, or the oldest active lot when no identifier is supplied.
    /// </summary>
    /// <param name="lotRepository">Parking lot repository.</param>
    /// <param name="lotIdOrCode">Optional lot GUID or code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resolved parking lot, or <c>null</c> if none matches.</returns>
    public static async Task<ParkingLot?> ResolveLotAsync(
        IParkingLotRepository lotRepository,
        string? lotIdOrCode,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(lotIdOrCode))
        {
            if (Guid.TryParse(lotIdOrCode.Trim(), out var lotGuid))
            {
                var lot = await lotRepository.GetByIdAsync(lotGuid, cancellationToken);
                return lot ?? await lotRepository.GetSummaryAsync(lotGuid, cancellationToken);
            }

            return await lotRepository.GetByCodeAsync(lotIdOrCode.Trim(), cancellationToken);
        }

        var allLots = await lotRepository.GetAllAsync(cancellationToken);
        return allLots.FirstOrDefault(l => l.IsActive);
    }

    public static async Task<PricingTerms> GetEffectivePricingAsync(
        ILotPricingRepository pricingRepository,
        Guid lotId,
        CancellationToken cancellationToken)
    {
        if (lotId == Guid.Empty)
        {
            return PricingTerms.Default;
        }

        var policy = await pricingRepository.GetEffectiveAsync(lotId, DateTime.UtcNow, cancellationToken);
        return policy?.Terms ?? PricingTerms.Default;
    }
}

/// <summary>A lot as other services read it over gRPC (GetParkingLotById).</summary>
/// <param name="ParkingLotId">The lot id.</param>
/// <param name="Name">The lot name.</param>
/// <param name="Address">The lot address.</param>
/// <param name="TotalSlots">Number of slots.</param>
/// <param name="AvailableSlots">Slots currently available.</param>
/// <param name="IsActive">Whether the lot is active.</param>
/// <param name="ManagerUserId">The owning manager; null when none.</param>
/// <param name="Code">The lot code (Workforce picks the starting positions by it).</param>
/// <param name="Latitude">Lot latitude.</param>
/// <param name="Longitude">Lot longitude.</param>
/// <param name="EntranceLatitude">Entrance latitude (attendance location check); null when not set.</param>
/// <param name="EntranceLongitude">Entrance longitude; null when not set.</param>
public sealed record ParkingLotSummaryGrpcDto(
    Guid ParkingLotId,
    string Name,
    string Address,
    int TotalSlots,
    int AvailableSlots,
    bool IsActive,
    Guid? ManagerUserId,
    string Code,
    decimal Latitude,
    decimal Longitude,
    decimal? EntranceLatitude,
    decimal? EntranceLongitude);

public sealed record GetParkingLotSummaryForGrpcQuery(string ParkingLotIdOrCode) : IRequest<ParkingLotSummaryGrpcDto?>;

public sealed class GetParkingLotSummaryForGrpcHandler
    : IRequestHandler<GetParkingLotSummaryForGrpcQuery, ParkingLotSummaryGrpcDto?>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;

    public GetParkingLotSummaryForGrpcHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
    }

    public async Task<ParkingLotSummaryGrpcDto?> Handle(
        GetParkingLotSummaryForGrpcQuery request,
        CancellationToken cancellationToken)
    {
        var lot = await ParkingLotGrpcHelpers.ResolveLotAsync(_lotRepository, request.ParkingLotIdOrCode, cancellationToken);
        if (lot == null)
        {
            return null;
        }

        var totalSlots = await _slotRepository.CountByLotAsync(lot.Id, cancellationToken);
        var availableSlots = await _slotRepository.GetCountByStatusAsync(lot.Id, SlotStatus.Available, cancellationToken);

        return new ParkingLotSummaryGrpcDto(
            lot.Id,
            lot.Name,
            lot.Address,
            totalSlots,
            availableSlots,
            lot.IsActive,
            lot.ManagerId,
            lot.Code,
            lot.Latitude,
            lot.Longitude,
            lot.EntranceLatitude,
            lot.EntranceLongitude);
    }
}

public sealed record CheckSlotAvailabilityGrpcResult(
    bool IsAvailable,
    Guid? ParkingLotId,
    Guid? SlotId,
    int FloorNumber,
    string? SlotCode,
    PricingTerms Pricing);

public sealed record CheckSlotAvailabilityForGrpcQuery(
    string ParkingLotIdOrCode,
    string? PreferredSlotCode) : IRequest<CheckSlotAvailabilityGrpcResult?>;

public sealed class CheckSlotAvailabilityForGrpcHandler
    : IRequestHandler<CheckSlotAvailabilityForGrpcQuery, CheckSlotAvailabilityGrpcResult?>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly ILotPricingRepository _pricingRepository;

    public CheckSlotAvailabilityForGrpcHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        ILotPricingRepository pricingRepository)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _pricingRepository = pricingRepository;
    }

    public async Task<CheckSlotAvailabilityGrpcResult?> Handle(
        CheckSlotAvailabilityForGrpcQuery request,
        CancellationToken cancellationToken)
    {
        var lot = await ParkingLotGrpcHelpers.ResolveLotAsync(_lotRepository, request.ParkingLotIdOrCode, cancellationToken);
        if (lot == null)
        {
            return null;
        }

        var slots = (await _slotRepository.GetSlotsByLotAsync(lot.Id, cancellationToken))
            .Where(s => !s.IsEffectivePenaltySlot)
            .ToList();
        var availableSlot = !string.IsNullOrWhiteSpace(request.PreferredSlotCode)
            ? slots.FirstOrDefault(s =>
                s.SlotCode.Equals(request.PreferredSlotCode.Trim(), StringComparison.OrdinalIgnoreCase) &&
                s.Status == SlotStatus.Available)
            : slots.FirstOrDefault(s => s.Status == SlotStatus.Available);

        if (availableSlot == null && !string.IsNullOrWhiteSpace(request.PreferredSlotCode))
        {
            availableSlot = slots.FirstOrDefault(s => s.Status == SlotStatus.Available);
        }

        var pricing = await ParkingLotGrpcHelpers.GetEffectivePricingAsync(_pricingRepository, lot.Id, cancellationToken);

        return availableSlot == null
            ? new CheckSlotAvailabilityGrpcResult(false, lot.Id, null, 0, null, pricing)
            : new CheckSlotAvailabilityGrpcResult(
                true,
                lot.Id,
                availableSlot.Id,
                availableSlot.Floor?.FloorNumber ?? 0,
                availableSlot.SlotCode,
                pricing);
    }
}

/// <summary>Slot, tariff and dynamic pricing chosen for a check-in.</summary>
/// <param name="FoundSlot">Whether a slot can be occupied.</param>
/// <param name="LotId">Resolved lot, if any.</param>
/// <param name="SlotCodeToUse">Slot to occupy.</param>
/// <param name="Pricing">Tariff in force (prices and weekly peak schedule sent to Session).</param>
/// <param name="DynamicPricing">Peak multiplier at check-in (meaning of <c>dynamic_multiplier</c>).</param>
public sealed record PrepareOccupySlotResult(
    bool FoundSlot,
    Guid? LotId,
    string? SlotCodeToUse,
    PricingTerms Pricing,
    DynamicPricingDecision DynamicPricing);

public sealed record PrepareOccupySlotQuery(
    string ParkingLotIdOrCode,
    string? RequestedSlotCode,
    string? SessionId) : IRequest<PrepareOccupySlotResult>;

public sealed class PrepareOccupySlotHandler : IRequestHandler<PrepareOccupySlotQuery, PrepareOccupySlotResult>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly ILotPricingRepository _pricingRepository;
    private readonly ILogger<PrepareOccupySlotHandler> _logger;

    public PrepareOccupySlotHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository,
        ILotPricingRepository pricingRepository,
        ILogger<PrepareOccupySlotHandler> logger)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
        _pricingRepository = pricingRepository;
        _logger = logger;
    }

    /// <summary>
    /// Picks the slot to occupy and the tariff in force, and decides the dynamic pricing of the check-in.
    /// </summary>
    /// <param name="request">Lot, requested slot and session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The slot, tariff (with weekly peak schedule) and peak multiplier at check-in.</returns>
    public async Task<PrepareOccupySlotResult> Handle(PrepareOccupySlotQuery request, CancellationToken cancellationToken)
    {
        var lot = await ParkingLotGrpcHelpers.ResolveLotAsync(_lotRepository, request.ParkingLotIdOrCode, cancellationToken);
        Guid? lotId = lot?.Id;

        var slotCodeToUse = request.RequestedSlotCode?.Trim();
        if (string.IsNullOrWhiteSpace(slotCodeToUse) && lot != null)
        {
            var slots = await _slotRepository.GetSlotsByLotAsync(lot.Id, cancellationToken);
            slotCodeToUse = slots.FirstOrDefault(s => s.Status == SlotStatus.Available && !s.IsEffectivePenaltySlot)?.SlotCode;
        }

        if (string.IsNullOrWhiteSpace(slotCodeToUse))
        {
            return new PrepareOccupySlotResult(false, lotId, null, PricingTerms.Default, DynamicPricingDecision.Standard);
        }

        var effectiveLotId = lot?.Id ?? Guid.Empty;
        var pricing = await ParkingLotGrpcHelpers.GetEffectivePricingAsync(_pricingRepository, effectiveLotId, cancellationToken);
        var dynamicPricing = await EvaluateDynamicPricingAsync(
            effectiveLotId, slotCodeToUse, pricing, request.SessionId, cancellationToken);

        return new PrepareOccupySlotResult(true, lotId, slotCodeToUse, pricing, dynamicPricing);
    }

    /// <summary>
    /// Decides the dynamic pricing of a check-in: the peak multiplier at entry (capped), kept for Sessions that bill the
    /// whole stay with it. How full the lot is does not change the price.
    /// </summary>
    /// <param name="lotId">Lot; empty when unknown.</param>
    /// <param name="slotCode">Slot being occupied.</param>
    /// <param name="pricing">Tariff in force.</param>
    /// <param name="sessionId">Session id, for the log.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The decision; <see cref="DynamicPricingDecision.Standard"/> for a booked slot, an unknown lot or an error.</returns>
    private async Task<DynamicPricingDecision> EvaluateDynamicPricingAsync(
        Guid lotId, string slotCode, PricingTerms pricing, string? sessionId, CancellationToken cancellationToken)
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

            var decision = DynamicPricingPolicy.Evaluate(pricing, DateTime.UtcNow);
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
}

/// <summary>Tariff in force for a lot, returned by the GetLotPricing rpc.</summary>
/// <param name="ParkingLotId">Lot identifier.</param>
/// <param name="HasTariff">False when the lot has no tariff version and <paramref name="Pricing"/> is the default.</param>
/// <param name="Pricing">Tariff in force now (prices and weekly peak schedule).</param>
public sealed record LotPricingGrpcResult(Guid ParkingLotId, bool HasTariff, PricingTerms Pricing);

/// <summary>Reads the tariff in force for a lot.</summary>
/// <param name="ParkingLotId">Lot identifier.</param>
public sealed record GetLotPricingForGrpcQuery(Guid ParkingLotId) : IRequest<LotPricingGrpcResult?>;

public sealed class GetLotPricingForGrpcHandler : IRequestHandler<GetLotPricingForGrpcQuery, LotPricingGrpcResult?>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly ILotPricingRepository _pricingRepository;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="lotRepository">Lot repository.</param>
    /// <param name="pricingRepository">Tariff repository.</param>
    public GetLotPricingForGrpcHandler(
        IParkingLotRepository lotRepository,
        ILotPricingRepository pricingRepository)
    {
        _lotRepository = lotRepository;
        _pricingRepository = pricingRepository;
    }

    /// <summary>
    /// Returns the tariff in force for an active lot (the rpc sends its weekly peak schedule with it).
    /// </summary>
    /// <param name="request">Lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The tariff, or null when the lot does not exist or is inactive.</returns>
    public async Task<LotPricingGrpcResult?> Handle(GetLotPricingForGrpcQuery request, CancellationToken cancellationToken)
    {
        var lot = await _lotRepository.GetSummaryAsync(request.ParkingLotId, cancellationToken);
        if (lot == null || !lot.IsActive)
        {
            return null;
        }

        var policy = await _pricingRepository.GetEffectiveAsync(lot.Id, DateTime.UtcNow, cancellationToken);
        var pricing = policy?.Terms ?? PricingTerms.Default;
        return new LotPricingGrpcResult(lot.Id, policy != null, pricing);
    }
}

public sealed record CheckStaffLotAssignmentGrpcResult(bool IsAssigned, string Message, string LotName);

/// <summary>
/// Query checking whether a staff member is assigned and allowed to operate at a parking lot.
/// </summary>
/// <param name="StaffUserId">The staff user identifier.</param>
/// <param name="ParkingLotIdOrCode">Target parking lot ID, code, or empty for single-lot default.</param>
/// <param name="SkipShiftCheck">True only in authorized Demo mode to bypass scheduled shift timing while preserving lot assignment verification.</param>
public sealed record CheckStaffLotAssignmentForGrpcQuery(
    Guid StaffUserId,
    string ParkingLotIdOrCode,
    bool SkipShiftCheck = false) : IRequest<CheckStaffLotAssignmentGrpcResult>;

public sealed class CheckStaffLotAssignmentForGrpcHandler
    : IRequestHandler<CheckStaffLotAssignmentForGrpcQuery, CheckStaffLotAssignmentGrpcResult>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IStaffAssignmentRepository _staffAssignmentRepository;

    private readonly IWorkforceGateway? _workforce;

    public CheckStaffLotAssignmentForGrpcHandler(
        IParkingLotRepository lotRepository,
        IStaffAssignmentRepository staffAssignmentRepository,
        IWorkforceGateway? workforce = null)
    {
        _lotRepository = lotRepository;
        _staffAssignmentRepository = staffAssignmentRepository;
        _workforce = workforce;
    }

    /// <summary>
    /// Checks whether a staff member is actively assigned and on scheduled shift at the specified parking lot.
    /// </summary>
    /// <param name="request">Staff user ID and parking lot ID or code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Assignment check result with lot metadata and localized message.</returns>
    public async Task<CheckStaffLotAssignmentGrpcResult> Handle(
        CheckStaffLotAssignmentForGrpcQuery request,
        CancellationToken cancellationToken)
    {
        var lot = await ParkingLotGrpcHelpers.ResolveLotAsync(_lotRepository, request.ParkingLotIdOrCode, cancellationToken);
        if (lot == null)
        {
            return new CheckStaffLotAssignmentGrpcResult(false, ErrorCodes.MSG_LOT_NOT_FOUND, string.Empty);
        }

        var assignments = await _staffAssignmentRepository.GetActiveAssignmentsByStaffIdAsync(request.StaffUserId, cancellationToken);
        var match = assignments.FirstOrDefault(a => a.ParkingLotId == lot.Id);
        if (match != null && !request.SkipShiftCheck && !await IsWithinScheduledShiftAsync(request.StaffUserId, lot.Id, cancellationToken))
        {
            // Being assigned to the lot is not enough: outside their shift staff must not read bookings or check cars in (row 18).
            return new CheckStaffLotAssignmentGrpcResult(false, string.Format(ParkingLotMessages.StaffOffShift, lot.Name), lot.Name);
        }

        return match != null
            ? new CheckStaffLotAssignmentGrpcResult(true, ErrorCodes.MSG_STAFF_ALREADY_ASSIGNED, lot.Name)
            : new CheckStaffLotAssignmentGrpcResult(false, string.Format(ErrorCodes.MSG_STAFF_NOT_ASSIGNED_TO_LOT, lot.Name, lot.Code), lot.Name);
    }

    // Shifts live in the Workforce service since Sprint 5; it applies the roster and grace rule.
    private async Task<bool> IsWithinScheduledShiftAsync(Guid staffUserId, Guid lotId, CancellationToken cancellationToken) =>
        _workforce == null || await _workforce.IsStaffOnShiftAsync(staffUserId, lotId, cancellationToken);
}

public sealed record ActiveStaffAssignmentGrpcItem(
    Guid AssignmentId,
    Guid StaffUserId,
    Guid ParkingLotId,
    string LotName,
    string LotCode,
    DateTimeOffset AssignedFrom,
    Guid? LotManagerUserId);

/// <summary>The active staff assignments of one lot, for the Workforce service.</summary>
/// <param name="ParkingLotId">The parking lot id.</param>
public sealed record ListLotStaffAssignmentsForGrpcQuery(Guid ParkingLotId) : IRequest<List<ActiveStaffAssignmentGrpcItem>>;

/// <summary>Handles <see cref="ListLotStaffAssignmentsForGrpcQuery"/>.</summary>
public sealed class ListLotStaffAssignmentsForGrpcHandler
    : IRequestHandler<ListLotStaffAssignmentsForGrpcQuery, List<ActiveStaffAssignmentGrpcItem>>
{
    private readonly IStaffAssignmentRepository _staffAssignmentRepository;
    private readonly IParkingLotRepository _lotRepository;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="staffAssignmentRepository">Staff assignment repository.</param>
    /// <param name="lotRepository">Parking lot repository.</param>
    public ListLotStaffAssignmentsForGrpcHandler(
        IStaffAssignmentRepository staffAssignmentRepository,
        IParkingLotRepository lotRepository)
    {
        _staffAssignmentRepository = staffAssignmentRepository;
        _lotRepository = lotRepository;
    }

    /// <summary>
    /// Lists the staff currently on duty at the lot; empty when the lot does not exist.
    /// </summary>
    /// <param name="request">The lot to list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One item per active assignment.</returns>
    public async Task<List<ActiveStaffAssignmentGrpcItem>> Handle(
        ListLotStaffAssignmentsForGrpcQuery request,
        CancellationToken cancellationToken)
    {
        var lot = await _lotRepository.GetSummaryAsync(request.ParkingLotId, cancellationToken);
        if (lot == null)
        {
            return [];
        }

        var assignments = await _staffAssignmentRepository.GetActiveAssignmentsByLotIdAsync(lot.Id, cancellationToken);
        return assignments
            .Select(a => new ActiveStaffAssignmentGrpcItem(a.Id, a.StaffUserId, lot.Id, lot.Name, lot.Code, a.AssignedFrom, lot.ManagerId))
            .ToList();
    }
}

public sealed record GetActiveStaffAssignmentsForGrpcQuery(
    IReadOnlySet<Guid> StaffUserIds) : IRequest<List<ActiveStaffAssignmentGrpcItem>>;

public sealed class GetActiveStaffAssignmentsForGrpcHandler
    : IRequestHandler<GetActiveStaffAssignmentsForGrpcQuery, List<ActiveStaffAssignmentGrpcItem>>
{
    private readonly IStaffAssignmentRepository _staffAssignmentRepository;

    public GetActiveStaffAssignmentsForGrpcHandler(IStaffAssignmentRepository staffAssignmentRepository)
    {
        _staffAssignmentRepository = staffAssignmentRepository;
    }

    public async Task<List<ActiveStaffAssignmentGrpcItem>> Handle(
        GetActiveStaffAssignmentsForGrpcQuery request,
        CancellationToken cancellationToken)
    {
        var assignments = await _staffAssignmentRepository.GetAllAssignmentsAsync(
            parkingLotId: null,
            staffUserId: null,
            activeOnly: true,
            ct: cancellationToken);

        var items = new List<ActiveStaffAssignmentGrpcItem>();
        foreach (var a in assignments)
        {
            if (request.StaffUserIds.Count > 0 && !request.StaffUserIds.Contains(a.StaffUserId))
            {
                continue;
            }

            items.Add(new ActiveStaffAssignmentGrpcItem(
                a.Id,
                a.StaffUserId,
                a.ParkingLotId,
                a.ParkingLot?.Name ?? string.Empty,
                a.ParkingLot?.Code ?? string.Empty,
                a.AssignedFrom,
                a.ParkingLot?.ManagerId));
        }

        return items;
    }
}

public sealed record BookableSlotGrpcResult(
    bool Found,
    bool IsBookable,
    string Reason,
    Guid SlotId,
    string SlotCode,
    Guid FloorId,
    int FloorNumber,
    Guid ZoneId,
    string VehicleType,
    string CurrentStatus,
    Guid ParkingLotId,
    string ParkingLotName);

public sealed record GetBookableSlotForGrpcQuery(Guid SlotId, Guid? ParkingLotId) : IRequest<BookableSlotGrpcResult>;

public sealed class GetBookableSlotForGrpcHandler : IRequestHandler<GetBookableSlotForGrpcQuery, BookableSlotGrpcResult>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IParkingLotRepository _lotRepository;

    public GetBookableSlotForGrpcHandler(
        IParkingSlotRepository slotRepository,
        IParkingLotRepository lotRepository)
    {
        _slotRepository = slotRepository;
        _lotRepository = lotRepository;
    }

    /// <summary>
    /// Evaluates whether a parking slot exists, belongs to the specified lot, and is bookable.
    /// </summary>
    /// <param name="request">Query containing slot identifier and optional parking lot identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Bookable slot evaluation result.</returns>
    public async Task<BookableSlotGrpcResult> Handle(GetBookableSlotForGrpcQuery request, CancellationToken cancellationToken)
    {
        var slot = await _slotRepository.GetByIdAsync(request.SlotId, cancellationToken);
        if (slot == null)
        {
            return new BookableSlotGrpcResult(false, false, ErrorCodes.MSG_SLOT_NOT_FOUND, Guid.Empty, string.Empty, Guid.Empty, 0, Guid.Empty, string.Empty, string.Empty, Guid.Empty, string.Empty);
        }

        if (request.ParkingLotId.HasValue && request.ParkingLotId.Value != Guid.Empty && slot.ParkingLotId != request.ParkingLotId.Value)
        {
            return new BookableSlotGrpcResult(true, false, "Ô đỗ không thuộc bãi đỗ xe đã chọn.", Guid.Empty, string.Empty, Guid.Empty, 0, Guid.Empty, string.Empty, string.Empty, Guid.Empty, string.Empty);
        }

        var lot = await _lotRepository.GetByIdAsync(slot.ParkingLotId, cancellationToken);
        var lotName = lot?.Name ?? string.Empty;

        if (!slot.IsActive)
        {
            return new BookableSlotGrpcResult(true, false, "Ô đỗ hiện đang ngưng hoạt động.", Guid.Empty, string.Empty, Guid.Empty, 0, Guid.Empty, string.Empty, string.Empty, Guid.Empty, string.Empty);
        }

        if (slot.Floor?.Status == FloorStatus.Maintenance)
        {
            return new BookableSlotGrpcResult(true, false, "Tầng chứa ô đỗ đang trong trạng thái bảo trì.", Guid.Empty, string.Empty, Guid.Empty, 0, Guid.Empty, string.Empty, string.Empty, Guid.Empty, string.Empty);
        }

        if (slot.IsEffectivePenaltySlot)
        {
            return new BookableSlotGrpcResult(true, false, "Ô đỗ thuộc khu vực phạt, không thể đặt trước.", Guid.Empty, string.Empty, Guid.Empty, 0, Guid.Empty, string.Empty, string.Empty, Guid.Empty, string.Empty);
        }

        var now = DateTime.UtcNow;
        var isSlotCurrentlyHeld = slot.Status == SlotStatus.Reserved && slot.ReservedUntil.HasValue && slot.ReservedUntil.Value > now;
        var isBookable = slot.Status == SlotStatus.Available || (!isSlotCurrentlyHeld && slot.Status == SlotStatus.Reserved);

        return new BookableSlotGrpcResult(
            true,
            isBookable,
            isBookable ? string.Empty : "Ô đỗ hiện không ở trạng thái sẵn sàng.",
            slot.Id,
            slot.SlotCode,
            slot.FloorId,
            slot.Floor?.FloorNumber ?? 0,
            slot.ZoneId,
            slot.SlotType.Normalize().ToString(),
            slot.Status.ToString(),
            slot.ParkingLotId,
            lotName);
    }
}

public sealed record SlotOfLotGrpcItem(
    Guid SlotId,
    string SlotCode,
    Guid FloorId,
    int FloorNumber,
    Guid ZoneId,
    string ZoneName,
    string SlotType,
    string CurrentStatus,
    bool IsActive);

public sealed record SlotsOfLotGrpcResult(Guid ParkingLotId, string ParkingLotName, List<SlotOfLotGrpcItem> Slots);

public sealed record GetSlotsOfLotForGrpcQuery(Guid ParkingLotId, int? FloorNumber) : IRequest<SlotsOfLotGrpcResult?>;

public sealed class GetSlotsOfLotForGrpcHandler : IRequestHandler<GetSlotsOfLotForGrpcQuery, SlotsOfLotGrpcResult?>
{
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;

    public GetSlotsOfLotForGrpcHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
    }

    /// <summary>
    /// Returns all active slots of a lot (optionally filtered by floor) with normalized slot types for gRPC consumers.
    /// </summary>
    /// <param name="request">Lot and optional floor query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The lot slots result or <c>null</c> if the lot is not found.</returns>
    public async Task<SlotsOfLotGrpcResult?> Handle(GetSlotsOfLotForGrpcQuery request, CancellationToken cancellationToken)
    {
        var lot = await _lotRepository.GetByIdAsync(request.ParkingLotId, cancellationToken);
        if (lot == null)
        {
            return null;
        }

        var slots = await _slotRepository.GetSlotsOfLotAsync(request.ParkingLotId, request.FloorNumber, cancellationToken);
        var items = slots
            .Where(s => !s.IsEffectivePenaltySlot)
            .Select(s => new SlotOfLotGrpcItem(
            s.Id,
            s.SlotCode,
            s.FloorId,
            s.Floor?.FloorNumber ?? 0,
            s.ZoneId,
            s.Zone?.ZoneName ?? string.Empty,
            s.SlotType.Normalize().ToString(),
            s.Status.ToString(),
            s.IsActive)).ToList();

        return new SlotsOfLotGrpcResult(lot.Id, lot.Name, items);
    }
}

/// <summary>
/// Command to acquire or extend a temporary or paid reservation hold on a specific slot for an owning reservation.
/// </summary>
/// <param name="SlotId">Target parking slot identifier.</param>
/// <param name="UserId">Customer user identifier.</param>
/// <param name="PlateNumber">Vehicle plate number.</param>
/// <param name="ReservedUntilUtc">Hold expiration timestamp in UTC.</param>
/// <param name="ReservationId">Owning reservation or subscription identifier.</param>
public sealed record HoldSlotCommand(
    Guid SlotId,
    Guid UserId,
    string PlateNumber,
    DateTime ReservedUntilUtc,
    Guid? ReservationId = null) : IRequest<HoldSlotCommandResult>;

public sealed record HoldSlotCommandResult(
    bool Success,
    string Message,
    string SlotCode,
    Guid FloorId,
    Guid ZoneId,
    ParkingSlotDto? UpdatedSlotDto);

/// <summary>
/// Handles <see cref="HoldSlotCommand"/> using reservation-level ownership checks and atomic SQL conditional updates.
/// </summary>
public sealed class HoldSlotCommandHandler : IRequestHandler<HoldSlotCommand, HoldSlotCommandResult>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork? _unitOfWork;
    private readonly SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? _notifier;

    /// <summary>
    /// Initializes a new instance of <see cref="HoldSlotCommandHandler"/>.
    /// </summary>
    /// <param name="slotRepository">Slot repository.</param>
    /// <param name="unitOfWork">Optional unit of work.</param>
    /// <param name="notifier">Optional SignalR notifier.</param>
    public HoldSlotCommandHandler(
        IParkingSlotRepository slotRepository,
        IUnitOfWork? unitOfWork = null,
        SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? notifier = null)
    {
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    /// <summary>
    /// Acquires or extends a reservation hold only if the slot is free, expired, or owned by the same reservation.
    /// </summary>
    /// <param name="request">Hold command containing slot, user, plate, deadline, and reservation ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Hold result including success flag and slot location metadata.</returns>
    public async Task<HoldSlotCommandResult> Handle(HoldSlotCommand request, CancellationToken cancellationToken)
    {
        var slot = await _slotRepository.GetByIdAsync(request.SlotId, cancellationToken);
        if (slot == null || !slot.IsActive)
        {
            return new HoldSlotCommandResult(false, ErrorCodes.MSG_SLOT_NOT_FOUND, string.Empty, Guid.Empty, Guid.Empty, null);
        }

        // The booked car is already parked here (checked in up to 15 minutes early or during its window):
        // nothing to hold, and reporting "busy" would make Booking move the booking to another slot.
        if (slot.Status == SlotStatus.Occupied && SamePlate(slot.CurrentPlateNumber, request.PlateNumber))
        {
            return new HoldSlotCommandResult(true, "Xe của lượt đặt đã vào ô.", slot.SlotCode, slot.FloorId, slot.ZoneId, null);
        }

        var now = DateTime.UtcNow;
        var hasActiveHold = slot.Status == SlotStatus.Reserved
            && slot.ReservedUntil.HasValue
            && slot.ReservedUntil.Value > now;

        bool ownedByCaller = false;
        string? expectedLegacyPlate = null;
        if (hasActiveHold)
        {
            if (slot.ReservedByReservationId.HasValue)
            {
                ownedByCaller = request.ReservationId.HasValue && slot.ReservedByReservationId.Value == request.ReservationId.Value;
            }
            else
            {
                // Legacy hold without ReservationId: adopt only when the unique user + plate matches.
                ownedByCaller = slot.ReservedByUserId == request.UserId && SamePlate(slot.CurrentPlateNumber, request.PlateNumber);
                expectedLegacyPlate = slot.CurrentPlateNumber;
            }

            if (!ownedByCaller)
            {
                return new HoldSlotCommandResult(false, "Ô đỗ hiện đang bận hoặc đang được giữ bởi lượt đặt khác.", string.Empty, Guid.Empty, Guid.Empty, null);
            }

            var needsAdoption = !slot.ReservedByReservationId.HasValue && request.ReservationId.HasValue;
            if (!needsAdoption && slot.ReservedUntil >= request.ReservedUntilUtc.AddSeconds(-30))
            {
                return new HoldSlotCommandResult(true, "Ô đỗ đã được giữ trước đó.", slot.SlotCode, slot.FloorId, slot.ZoneId, null);
            }
        }
        else if (slot.Status is SlotStatus.Occupied or SlotStatus.Maintenance or SlotStatus.Unavailable)
        {
            return new HoldSlotCommandResult(false, "Ô đỗ hiện đang bận hoặc đang bảo trì.", string.Empty, Guid.Empty, Guid.Empty, null);
        }

        var sqlUpdated = await _slotRepository.TryAcquireOrExtendHoldSqlAsync(
            slot.Id,
            request.ReservationId,
            request.UserId,
            request.PlateNumber,
            expectedLegacyPlate,
            request.ReservedUntilUtc,
            now,
            cancellationToken);

        if (sqlUpdated == false)
        {
            return new HoldSlotCommandResult(false, "Ô đỗ hiện đang bận hoặc đang được giữ bởi lượt đặt khác.", string.Empty, Guid.Empty, Guid.Empty, null);
        }

        slot.MarkAsReserved(request.UserId, request.PlateNumber, request.ReservedUntilUtc, request.ReservationId);
        if (sqlUpdated == null)
        {
            await _slotRepository.UpdateAsync(slot, cancellationToken);
            if (_unitOfWork != null)
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }

        var dto = ParkingSlotDto.From(slot);
        if (_notifier != null)
        {
            await _notifier.NotifySlotStatusChangedAsync(dto, cancellationToken);
        }

        return new HoldSlotCommandResult(true, "Giữ ô đỗ thành công.", slot.SlotCode, slot.FloorId, slot.ZoneId, dto);
    }

    private static bool SamePlate(string? a, string? b)
    {
        static string Key(string? p) => new string((p ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return !string.IsNullOrEmpty(Key(a)) && Key(a) == Key(b);
    }
}

/// <summary>
/// Command to release a slot reservation hold only when still owned by the requesting reservation or expected plate.
/// </summary>
/// <param name="SlotId">Target parking slot identifier.</param>
/// <param name="ExpectedPlate">When set without <paramref name="ReservationId"/>, a hold for another plate is left untouched.</param>
/// <param name="ReservationId">Owning reservation or subscription identifier.</param>
public sealed record ReleaseSlotHoldCommand(
    Guid SlotId,
    string? ExpectedPlate = null,
    Guid? ReservationId = null) : IRequest<ReleaseSlotHoldCommandResult>;

public sealed record ReleaseSlotHoldCommandResult(
    bool Success,
    string Message,
    ParkingSlotDto? UpdatedSlotDto);

/// <summary>
/// Handles <see cref="ReleaseSlotHoldCommand"/> using reservation ownership checks and atomic conditional SQL updates.
/// </summary>
public sealed class ReleaseSlotHoldCommandHandler : IRequestHandler<ReleaseSlotHoldCommand, ReleaseSlotHoldCommandResult>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork? _unitOfWork;
    private readonly SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? _notifier;

    /// <summary>
    /// Initializes a new instance of <see cref="ReleaseSlotHoldCommandHandler"/>.
    /// </summary>
    /// <param name="slotRepository">Slot repository.</param>
    /// <param name="unitOfWork">Optional unit of work.</param>
    /// <param name="notifier">Optional SignalR notifier.</param>
    public ReleaseSlotHoldCommandHandler(
        IParkingSlotRepository slotRepository,
        IUnitOfWork? unitOfWork = null,
        SmartParking.Parking.Application.Interfaces.ILotStatusChangedNotifier? notifier = null)
    {
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
    }

    private static string PlateKey(string plate) =>
        new string(plate.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    /// <summary>
    /// Releases a held slot back to <see cref="SlotStatus.Available"/> (or armed Safety Switch status)
    /// when ownership matches, leaving holds belonging to newer reservations or occupied vehicles intact.
    /// </summary>
    /// <param name="request">Release hold command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Release outcome and optional updated slot DTO.</returns>
    public async Task<ReleaseSlotHoldCommandResult> Handle(ReleaseSlotHoldCommand request, CancellationToken cancellationToken)
    {
        var slot = await _slotRepository.GetByIdAsync(request.SlotId, cancellationToken);
        if (slot == null)
        {
            return new ReleaseSlotHoldCommandResult(false, ErrorCodes.MSG_SLOT_NOT_FOUND, null);
        }

        if (slot.Status == SlotStatus.Available)
        {
            return new ReleaseSlotHoldCommandResult(true, "Ô đỗ đã ở trạng thái trống.", null);
        }

        if (slot.Status != SlotStatus.Reserved)
        {
            // Never overwrite an occupied car or maintenance slot on a late release call.
            return new ReleaseSlotHoldCommandResult(true, "Ô đỗ không còn ở trạng thái tạm giữ.", null);
        }

        string? expectedLegacyPlate = null;
        if (slot.ReservedByReservationId.HasValue)
        {
            if (request.ReservationId.HasValue)
            {
                if (request.ReservationId.Value != slot.ReservedByReservationId.Value)
                {
                    return new ReleaseSlotHoldCommandResult(false, "Ô đỗ đang được giữ cho lượt đặt khác.", null);
                }
            }
            else if (request.ExpectedPlate == null ||
                     string.IsNullOrWhiteSpace(slot.CurrentPlateNumber) ||
                     PlateKey(slot.CurrentPlateNumber) != PlateKey(request.ExpectedPlate))
            {
                return new ReleaseSlotHoldCommandResult(false, "Ô đỗ đang được giữ cho lượt đặt khác.", null);
            }
        }
        else if (request.ExpectedPlate != null && !string.IsNullOrWhiteSpace(slot.CurrentPlateNumber))
        {
            if (PlateKey(slot.CurrentPlateNumber) != PlateKey(request.ExpectedPlate))
            {
                return new ReleaseSlotHoldCommandResult(false, "Ô đỗ đang được giữ cho lượt đặt khác.", null);
            }

            expectedLegacyPlate = slot.CurrentPlateNumber;
        }

        var targetStatus = slot.PendingStatus ?? SlotStatus.Available;
        var sqlReservationId = slot.ReservedByReservationId;
        var now = DateTime.UtcNow;

        var sqlReleased = await _slotRepository.TryReleaseHoldSqlAsync(
            slot.Id,
            sqlReservationId,
            expectedLegacyPlate,
            targetStatus,
            now,
            cancellationToken);

        if (sqlReleased == false)
        {
            return new ReleaseSlotHoldCommandResult(false, "Ô đỗ đã chuyển sang trạng thái hoặc lượt đặt khác.", null);
        }

        if (targetStatus == SlotStatus.Available)
        {
            slot.MarkAsAvailable();
        }
        else
        {
            slot.UpdateStatus(targetStatus, null, null, null, null);
        }

        if (sqlReleased == null)
        {
            await _slotRepository.UpdateAsync(slot, cancellationToken);
            if (_unitOfWork != null)
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }

        var dto = ParkingSlotDto.From(slot);
        if (_notifier != null)
        {
            await _notifier.NotifySlotStatusChangedAsync(dto, cancellationToken);
        }

        return new ReleaseSlotHoldCommandResult(true, "Đã giải phóng ô đỗ.", dto);
    }
}

