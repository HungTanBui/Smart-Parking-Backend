using FluentValidation;
using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;

/// <summary>
/// Validator for the <see cref="CreatePendingReservationCommand"/> request payload.
/// </summary>
public class CreatePendingReservationCommandValidator : AbstractValidator<CreatePendingReservationCommand>
{
    /// <summary>
    /// Initializes a new instance of <see cref="CreatePendingReservationCommandValidator"/>.
    /// </summary>
    public CreatePendingReservationCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("ID người dùng không được để trống.");

        RuleFor(x => x.ParkingLotId)
            .NotEmpty().WithMessage("ID bãi đỗ xe không được để trống.");

        RuleFor(x => x.SlotId)
            .NotEqual(Guid.Empty).When(x => x.SlotId.HasValue).WithMessage("ID ô đỗ không hợp lệ.");

        RuleFor(x => x.PlateNumber)
            .NotEmpty().WithMessage("Biển số xe không được để trống.")
            .MaximumLength(20).WithMessage("Biển số xe không được vượt quá 20 ký tự.");

        RuleFor(x => x.StartTime)
            .Must(BeValidStartTime).WithMessage("Thời gian bắt đầu đặt chỗ không được ở quá xa trong quá khứ.");

        RuleFor(x => x.EndTime)
            .GreaterThan(x => x.StartTime).WithMessage("Thời gian kết thúc đặt chỗ phải lớn hơn thời gian bắt đầu.")
            .When(x => !x.IsMonthly);

        RuleFor(x => x.BookingType)
            .Must(t => string.IsNullOrWhiteSpace(t) || Enum.TryParse<BookingType>(t, ignoreCase: true, out _))
            .WithMessage("Loại đặt chỗ chỉ nhận Hourly hoặc Monthly.");
    }

    private static bool BeValidStartTime(DateTime startTime)
    {
        // Allow up to 10 minutes clock drift / user think time
        return startTime >= DateTime.UtcNow.AddMinutes(-10);
    }
}
