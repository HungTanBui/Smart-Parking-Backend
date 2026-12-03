using FluentValidation;
using MediatR;
using SmartParking.Booking.Application.Common;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetSlotAvailability;

/// <summary>
/// Query to find slots of a parking lot that can be reserved for the given time window [StartTime, EndTime) (UTC).
/// </summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="StartTime">Window start time (UTC).</param>
/// <param name="EndTime">Window end time (UTC).</param>
/// <param name="FloorNumber">Optional floor filter.</param>
public record GetSlotAvailabilityQuery(
    Guid ParkingLotId,
    DateTime StartTime,
    DateTime EndTime,
    int? FloorNumber = null) : IRequest<IReadOnlyList<BookableSlotDto>>;

/// <summary>
/// Validator for the slot availability query.
/// </summary>
public class GetSlotAvailabilityQueryValidator : AbstractValidator<GetSlotAvailabilityQuery>
{
    /// <summary>
    /// Initializes validation rules.
    /// </summary>
    public GetSlotAvailabilityQueryValidator()
    {
        RuleFor(x => x.ParkingLotId).NotEmpty().WithMessage("ID bãi đỗ xe không được để trống.");
        RuleFor(x => x.EndTime).GreaterThan(x => x.StartTime).WithMessage("Thời gian kết thúc phải lớn hơn thời gian bắt đầu.");
    }
}

/// <summary>
/// Handles slot availability calculation by querying slot metadata from Parking Service
/// and subtracting overlapping busy slots from Booking Service database.
/// </summary>
public class GetSlotAvailabilityQueryHandler : IRequestHandler<GetSlotAvailabilityQuery, IReadOnlyList<BookableSlotDto>>
{
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IReservationRepository _reservationRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetSlotAvailabilityQueryHandler"/>.
    /// </summary>
    /// <param name="parkingSlotGateway">Parking slot gateway.</param>
    /// <param name="reservationRepository">Reservation repository.</param>
    public GetSlotAvailabilityQueryHandler(
        IParkingSlotGateway parkingSlotGateway,
        IReservationRepository reservationRepository)
    {
        _parkingSlotGateway = parkingSlotGateway;
        _reservationRepository = reservationRepository;
    }

    /// <summary>
    /// Finds bookable slots for the target window while excluding slots still physically occupied.
    /// </summary>
    /// <param name="request">The query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of slimmed bookable slots.</returns>
    public async Task<IReadOnlyList<BookableSlotDto>> Handle(GetSlotAvailabilityQuery request, CancellationToken cancellationToken)
    {
        var allSlots = await _parkingSlotGateway.GetSlotsOfLotAsync(request.ParkingLotId, request.FloorNumber, cancellationToken);
        var busySlotIds = await _reservationRepository.GetBusySlotIdsAsync(request.ParkingLotId, request.StartTime, request.EndTime, cancellationToken);

        var startsSoon = request.StartTime <= DateTime.UtcNow.AddMinutes(15);

        return allSlots
            .Where(s => (!request.FloorNumber.HasValue || s.FloorNumber == request.FloorNumber.Value) &&
                        !busySlotIds.Contains(s.SlotId) &&
                        SlotBookingEligibility.CanReserve(s, startsSoon))
            .OrderBy(s => s.FloorNumber)
            .ThenBy(s => s.SlotCode, StringComparer.Ordinal)
            .Select(s => new BookableSlotDto(
                s.SlotId,
                s.SlotCode,
                s.FloorNumber,
                s.ZoneName,
                s.VehicleType))
            .ToList();
    }
}
