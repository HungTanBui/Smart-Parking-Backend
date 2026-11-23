using FluentValidation;
using MediatR;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationQuote;

/// <summary>
/// Query to calculate the price quote for a reservation before creating it (Bug H8).
/// </summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="StartTime">Start time (UTC).</param>
/// <param name="EndTime">End time (UTC).</param>
/// <param name="BookingType">Hourly or Monthly.</param>
public record GetReservationQuoteQuery(
    Guid ParkingLotId,
    DateTime StartTime,
    DateTime EndTime,
    string? BookingType = null) : IRequest<ReservationQuoteDto>
{
    /// <summary>
    /// Gets whether this quote is for a monthly reservation.
    /// </summary>
    public bool IsMonthly => string.Equals(BookingType, "Monthly", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Validator for the quote query.
/// </summary>
public class GetReservationQuoteQueryValidator : AbstractValidator<GetReservationQuoteQuery>
{
    /// <summary>
    /// Initializes validation rules.
    /// </summary>
    public GetReservationQuoteQueryValidator()
    {
        RuleFor(x => x.ParkingLotId).NotEmpty().WithMessage("ID bãi đỗ xe không được để trống.");
        RuleFor(x => x.EndTime).GreaterThan(x => x.StartTime).WithMessage("Thời gian kết thúc phải lớn hơn thời gian bắt đầu.")
            .When(x => !x.IsMonthly);
        // Same cap as booking: an unbounded range overflows the minute count and loops the overnight counter (QA-02 / SEC-03).
        RuleFor(x => x)
            .Must(x => x.EndTime - x.StartTime <= TimeSpan.FromHours(CreatePendingReservationCommandValidator.MaxHourlyDurationHours))
            .When(x => !x.IsMonthly && x.EndTime > x.StartTime)
            .WithName(nameof(GetReservationQuoteQuery.EndTime))
            .WithMessage($"Mỗi lượt đặt theo giờ tối đa {CreatePendingReservationCommandValidator.MaxHourlyDurationHours / 24} ngày; đặt dài hơn hãy chọn gói tháng.");
    }
}

/// <summary>
/// Handles price quote calculations based on effective lot pricing.
/// </summary>
public class GetReservationQuoteQueryHandler : IRequestHandler<GetReservationQuoteQuery, ReservationQuoteDto>
{
    private readonly IParkingSlotGateway _parkingSlotGateway;

    /// <summary>
    /// Initializes a new instance of <see cref="GetReservationQuoteQueryHandler"/>.
    /// </summary>
    /// <param name="parkingSlotGateway">Parking slot gateway.</param>
    public GetReservationQuoteQueryHandler(IParkingSlotGateway parkingSlotGateway)
    {
        _parkingSlotGateway = parkingSlotGateway;
    }

    /// <summary>
    /// Calculates pricing quote for the given lot and time range.
    /// </summary>
    /// <param name="request">The quote query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Price quote DTO.</returns>
    public async Task<ReservationQuoteDto> Handle(GetReservationQuoteQuery request, CancellationToken cancellationToken)
    {
        var pricingTerms = await _parkingSlotGateway.GetLotPricingAsync(request.ParkingLotId, cancellationToken);

        if (request.IsMonthly)
        {
            var endTime = request.StartTime.AddMonths(1);
            var hours = (endTime - request.StartTime).TotalHours;
            return new ReservationQuoteDto(
                request.ParkingLotId,
                request.StartTime,
                endTime,
                "Monthly",
                pricingTerms.MonthlyFee,
                hours,
                pricingTerms.HourlyPrice);
        }

        var calc = ReservationFeeCalculator.Calculate(request.StartTime, request.EndTime, pricingTerms);
        return new ReservationQuoteDto(
            request.ParkingLotId,
            request.StartTime,
            request.EndTime,
            "Hourly",
            calc.TotalAmount,
            calc.TotalMinutes / 60.0,
            pricingTerms.HourlyPrice);
    }
}
