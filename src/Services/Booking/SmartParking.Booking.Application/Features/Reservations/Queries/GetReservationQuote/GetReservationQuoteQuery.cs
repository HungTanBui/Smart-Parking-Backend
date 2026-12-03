using FluentValidation;
using MediatR;
using SmartParking.Booking.Application.Common.Time;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Features.Reservations.Common;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Application.Interfaces;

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
    /// Initializes validation rules: the same time limits as <see cref="CreatePendingReservationCommandValidator"/>, so
    /// a quote is only given for a booking that can be made, and its cost stays bounded (SEC-SEG-01).
    /// </summary>
    public GetReservationQuoteQueryValidator()
    {
        RuleFor(x => x.ParkingLotId).NotEmpty().WithMessage("ID bãi đỗ xe không được để trống.");

        RuleFor(x => x.StartTime)
            .Must(CreatePendingReservationCommandValidator.BeValidStartTime)
            .WithMessage("Thời gian bắt đầu đặt chỗ không được ở quá xa trong quá khứ.")
            .Must(start => start <= DateTime.UtcNow.AddDays(CreatePendingReservationCommandValidator.MaxAdvanceDays))
            .WithMessage($"Chỉ đặt trước tối đa {CreatePendingReservationCommandValidator.MaxAdvanceDays} ngày.");

        RuleFor(x => x)
            .Must(x => x.EndTime - x.StartTime <= TimeSpan.FromHours(CreatePendingReservationCommandValidator.MaxHourlyDurationHours))
            .When(x => !x.IsMonthly && x.EndTime > x.StartTime)
            .WithName(nameof(GetReservationQuoteQuery.EndTime))
            .WithMessage($"Mỗi lượt đặt theo giờ tối đa {CreatePendingReservationCommandValidator.MaxHourlyDurationHours / 24} ngày; đặt dài hơn hãy chọn gói tháng.");

        RuleFor(x => x.EndTime).GreaterThan(x => x.StartTime).WithMessage("Thời gian kết thúc phải lớn hơn thời gian bắt đầu.")
            .When(x => !x.IsMonthly);

        RuleFor(x => x.BookingType)
            .Must(t => string.IsNullOrWhiteSpace(t) || Enum.TryParse<BookingType>(t, ignoreCase: true, out _))
            .WithMessage("Loại đặt chỗ chỉ nhận Hourly hoặc Monthly.");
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
    /// Calculates pricing quote for the given lot and time range. An hourly booking is priced on its own times by the
    /// same function CreatePendingReservation charges with (peak hours by time segment), so quote and charge agree;
    /// times are read with the same UTC rule.
    /// </summary>
    /// <param name="request">The quote query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Price quote DTO.</returns>
    public async Task<ReservationQuoteDto> Handle(GetReservationQuoteQuery request, CancellationToken cancellationToken)
    {
        request = request with { StartTime = ReservationTime.ToUtc(request.StartTime), EndTime = ReservationTime.ToUtc(request.EndTime) };

        if (request.IsMonthly)
        {
            // Monthly passes have a flat price, never a peak surcharge
            var monthlyTerms = await _parkingSlotGateway.GetLotPricingAsync(request.ParkingLotId, cancellationToken);
            var endTime = request.StartTime.AddMonths(1);
            var hours = (endTime - request.StartTime).TotalHours;
            return new ReservationQuoteDto(
                request.ParkingLotId,
                request.StartTime,
                endTime,
                "Monthly",
                monthlyTerms.MonthlyFee,
                hours,
                monthlyTerms.HourlyPrice,
                BaseAmount: monthlyTerms.MonthlyFee,
                PeakLines: [],
                Blocks: []);
        }

        var (pricingTerms, fee) = await ReservationPricing.PriceHourlyAsync(
            _parkingSlotGateway, request.ParkingLotId, request.StartTime, request.EndTime, cancellationToken);
        return new ReservationQuoteDto(
            request.ParkingLotId,
            request.StartTime,
            request.EndTime,
            "Hourly",
            fee.Total,
            fee.RawMinutes / 60.0,
            pricingTerms.HourlyPrice,
            BaseAmount: fee.BaseTimeFee,
            PeakSurcharge: fee.PeakSurcharge,
            OvernightAmount: fee.OvernightFee,
            PeakMinutes: fee.PeakMinutes,
            OvernightPeriods: fee.OvernightPeriods,
            PeakLines: fee.PeakLines.Select(PeakLineDto.From).ToList(),
            Blocks: fee.Blocks.Select(FeeBlockDto.From).ToList());
    }
}
