using SmartParking.Booking.Application.Interfaces;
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
    /// <summary>Longest hourly booking (B-05): one week (Owner 23/11); longer stays use the monthly plan.</summary>
    public const int MaxHourlyDurationHours = 7 * 24;

    /// <summary>Furthest start date accepted (B-05). Assumption: 30 days, the horizon of the monthly plan.</summary>
    public const int MaxAdvanceDays = 30;

    /// <summary>How far in the past a start may be (clock drift / user think time); shared with the quote validator.</summary>
    public const int MaxPastStartMinutes = 10;

    /// <param name="vehicles">Vehicle ownership lookup (B-04).</param>
    public CreatePendingReservationCommandValidator(IVehicleOwnershipClient vehicles)
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("ID người dùng không được để trống.");

        RuleFor(x => x.ParkingLotId)
            .NotEmpty().WithMessage("ID bãi đỗ xe không được để trống.");

        RuleFor(x => x.SlotId)
            .NotEqual(Guid.Empty).When(x => x.SlotId.HasValue).WithMessage("ID ô đỗ không hợp lệ.");

        RuleFor(x => x.PlateNumber)
            .NotEmpty().WithMessage("Biển số xe không được để trống.")
            .MaximumLength(20).WithMessage("Biển số xe không được vượt quá 20 ký tự.")
            // Booking for another person's plate exposes and misuses their data (B-04 / F6).
            .MustAsync((cmd, plate, ct) => vehicles.IsPlateOwnedByAsync(cmd.UserId, plate, ct))
            .When(x => !string.IsNullOrWhiteSpace(x.PlateNumber))
            .WithMessage("Biển số này chưa được đăng ký trong danh sách xe của bạn.");

        RuleFor(x => x.StartTime)
            .Must(BeValidStartTime).WithMessage("Thời gian bắt đầu đặt chỗ không được ở quá xa trong quá khứ.")
            .Must(start => start <= DateTime.UtcNow.AddDays(MaxAdvanceDays))
            .WithMessage($"Chỉ đặt trước tối đa {MaxAdvanceDays} ngày.");

        RuleFor(x => x)
            .Must(x => x.EndTime - x.StartTime <= TimeSpan.FromHours(MaxHourlyDurationHours))
            .When(x => !x.IsMonthly && x.EndTime > x.StartTime)
            .WithName(nameof(CreatePendingReservationCommand.EndTime))
            .WithMessage($"Mỗi lượt đặt theo giờ tối đa {MaxHourlyDurationHours / 24} ngày; đặt dài hơn hãy chọn gói tháng.");

        RuleFor(x => x.EndTime)
            .GreaterThan(x => x.StartTime).WithMessage("Thời gian kết thúc đặt chỗ phải lớn hơn thời gian bắt đầu.")
            .When(x => !x.IsMonthly);

        RuleFor(x => x.BookingType)
            .Must(t => string.IsNullOrWhiteSpace(t) || Enum.TryParse<BookingType>(t, ignoreCase: true, out _))
            .WithMessage("Loại đặt chỗ chỉ nhận Hourly hoặc Monthly.");
    }

    /// <summary>
    /// Whether a start is not too far in the past (shared with the quote so both accept the same bookings).
    /// </summary>
    /// <param name="startTime">Requested start, UTC.</param>
    /// <returns>True when the start is at most <see cref="MaxPastStartMinutes"/> minutes ago.</returns>
    internal static bool BeValidStartTime(DateTime startTime)
    {
        // Allow some clock drift / user think time
        return startTime >= DateTime.UtcNow.AddMinutes(-MaxPastStartMinutes);
    }
}
