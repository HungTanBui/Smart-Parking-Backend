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
    /// Slots are locked as soon as they are reserved (Khôi 04/11), so a slot must be Available now as well as have no overlapping reservation.
    /// </summary>
    public static bool IsBookable(ParkingSlot slot) =>
        slot.IsActive && slot.DeletedAt == null && slot.Floor?.Status != FloorStatus.Maintenance && slot.Status == SlotStatus.Available;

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

        return slots
            .Where(s => !busy.Contains(s.Id) && IsBookable(s))
            .OrderBy(s => s.Floor?.FloorNumber)
            .ThenBy(s => s.SlotCode, StringComparer.Ordinal)
            .ToList();
    }
}
