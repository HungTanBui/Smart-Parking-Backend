using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;

/// <summary>
/// Slots of a lot that can be reserved for the window [StartTime, EndTime) (UTC).
/// </summary>
public record GetSlotAvailabilityQuery(Guid ParkingLotId, DateTime StartTime, DateTime EndTime, int? FloorNumber = null)
    : IRequest<IReadOnlyList<ParkingSlotDto>>;

public class GetSlotAvailabilityQueryValidator : AbstractValidator<GetSlotAvailabilityQuery>
{
    public GetSlotAvailabilityQueryValidator()
    {
        RuleFor(x => x.ParkingLotId).NotEmpty().WithMessage("ID bãi đỗ xe không được để trống.");
        RuleFor(x => x.EndTime).GreaterThan(x => x.StartTime).WithMessage("Thời gian kết thúc phải lớn hơn thời gian bắt đầu.");
    }
}

public class GetSlotAvailabilityQueryHandler : IRequestHandler<GetSlotAvailabilityQuery, IReadOnlyList<ParkingSlotDto>>
{
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IReservationRepository _reservationRepository;

    public GetSlotAvailabilityQueryHandler(IParkingSlotRepository slotRepository, IReservationRepository reservationRepository)
    {
        _slotRepository = slotRepository;
        _reservationRepository = reservationRepository;
    }

    public async Task<IReadOnlyList<ParkingSlotDto>> Handle(GetSlotAvailabilityQuery request, CancellationToken cancellationToken)
    {
        var free = await SlotAvailability.FindFreeSlotsAsync(
            _slotRepository, _reservationRepository, request.ParkingLotId, request.StartTime, request.EndTime, request.FloorNumber, cancellationToken);

        return free.Select(ParkingSlotDto.From).ToList();
    }
}

/// <summary>
/// Shared rule for "this slot can be reserved for a window", used by the availability query and by auto-pick on create.
/// </summary>
public static class SlotAvailability
{
    /// <summary>
    /// A booking whose window starts within this many minutes takes the slot now (it must be Available and is marked
    /// Reserved); a later booking only needs no overlapping reservation, because the car parked there now will be gone
    /// by then. Same length as the payment hold.
    /// </summary>
    public const int NearStartMinutes = 15;

    public static bool StartsSoon(DateTime startUtc, DateTime nowUtc) => startUtc <= nowUtc.AddMinutes(NearStartMinutes);

    /// <summary>
    /// The slot is held by this reservation's own payment hold, not by another booking of the same user
    /// (e.g. the car parked there now while a booking for tomorrow is cancelled).
    /// </summary>
    public static bool IsHeldBy(ParkingSlot slot, Reservation reservation) =>
        slot.Status == SlotStatus.Reserved && slot.ReservedByUserId == reservation.UserId &&
        slot.ReservedUntil.HasValue && Math.Abs((slot.ReservedUntil.Value - reservation.HoldExpiresAt).TotalSeconds) < 1;

    public static bool IsBookable(ParkingSlot slot, DateTime startUtc, DateTime nowUtc) =>
        slot.IsActive && slot.DeletedAt == null && slot.Floor?.Status != FloorStatus.Maintenance &&
        slot.Status is not (SlotStatus.Maintenance or SlotStatus.Unavailable) &&
        (!StartsSoon(startUtc, nowUtc) || slot.Status == SlotStatus.Available);

    public static async Task<IReadOnlyList<ParkingSlot>> FindFreeSlotsAsync(
        IParkingSlotRepository slotRepository,
        IReservationRepository reservationRepository,
        Guid lotId,
        DateTime startUtc,
        DateTime endUtc,
        int? floorNumber,
        CancellationToken cancellationToken)
    {
        var slots = await slotRepository.GetSlotsOfLotAsync(lotId, floorNumber, cancellationToken);
        var busy = await reservationRepository.GetBusySlotIdsAsync(lotId, startUtc, endUtc, cancellationToken);
        var now = DateTime.UtcNow;

        return slots
            .Where(s => !busy.Contains(s.Id) && IsBookable(s, startUtc, now))
            .OrderBy(s => s.Floor?.FloorNumber)
            .ThenBy(s => s.SlotCode, StringComparer.Ordinal)
            .ToList();
    }
}
