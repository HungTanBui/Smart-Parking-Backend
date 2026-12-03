using FluentValidation;
using MediatR;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetSlotSchedules;

/// <summary>
/// Query to retrieve active booked time intervals for parking slots within [From, To) (UTC).
/// </summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="From">Schedule query start time (UTC).</param>
/// <param name="To">Schedule query end time (UTC).</param>
/// <param name="SlotCode">Optional slot code filter.</param>
public sealed record GetSlotSchedulesQuery(
    Guid ParkingLotId,
    DateTime From,
    DateTime To,
    string? SlotCode = null) : IRequest<IReadOnlyList<SlotBookedIntervalDto>>;

/// <summary>
/// Validates parameters for <see cref="GetSlotSchedulesQuery"/>.
/// </summary>
public class GetSlotSchedulesQueryValidator : AbstractValidator<GetSlotSchedulesQuery>
{
    private const int MaxQuerySpanDays = 31;

    /// <summary>
    /// Initializes validation rules for schedule interval queries.
    /// </summary>
    public GetSlotSchedulesQueryValidator()
    {
        RuleFor(x => x.ParkingLotId)
            .NotEmpty()
            .WithMessage("ID bãi đỗ xe không được để trống.");

        RuleFor(x => x.To)
            .GreaterThan(x => x.From)
            .WithMessage("Thời gian kết thúc phải lớn hơn thời gian bắt đầu.");

        RuleFor(x => x)
            .Must(x => (x.To - x.From).TotalDays <= MaxQuerySpanDays)
            .When(x => x.To > x.From)
            .WithMessage($"Khoảng thời gian tra cứu lịch đặt chỗ tối đa là {MaxQuerySpanDays} ngày.");
    }
}

/// <summary>
/// Handles retrieval of privacy-safe booked slot intervals for map and booking schedule displays.
/// </summary>
public class GetSlotSchedulesQueryHandler : IRequestHandler<GetSlotSchedulesQuery, IReadOnlyList<SlotBookedIntervalDto>>
{
    private readonly IReservationRepository _reservationRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetSlotSchedulesQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    public GetSlotSchedulesQueryHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    /// <summary>
    /// Fetches all confirmed and unexpired pending reservation intervals overlapping [From, To).
    /// </summary>
    /// <param name="request">The schedule query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Chronologically ordered list of slimmed <see cref="SlotBookedIntervalDto"/> records.</returns>
    public async Task<IReadOnlyList<SlotBookedIntervalDto>> Handle(
        GetSlotSchedulesQuery request,
        CancellationToken cancellationToken)
    {
        var intervals = await _reservationRepository.GetActiveIntervalsByLotAsync(
            request.ParkingLotId,
            request.From,
            request.To,
            request.SlotCode,
            cancellationToken);

        return intervals
            .Select(i => new SlotBookedIntervalDto(i.SlotCode, i.StartTime, i.EndTime))
            .ToList();
    }
}
