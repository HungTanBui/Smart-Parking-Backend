using FluentValidation;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;

/// <summary>
/// Validates <see cref="CreateSubscriptionCommand"/> inputs.
/// </summary>
public class CreateSubscriptionCommandValidator : AbstractValidator<CreateSubscriptionCommand>
{
    /// <summary>
    /// Initializes validation rules for creating a monthly subscription.
    /// </summary>
    public CreateSubscriptionCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("Người dùng không hợp lệ.");

        RuleFor(x => x.ParkingLotId)
            .NotEmpty().WithMessage("Vui lòng chọn bãi đỗ xe.");

        RuleFor(x => x.PlanType)
            .NotEmpty().WithMessage("Vui lòng chọn loại gói vé tháng (Fixed hoặc Random).")
            .Must(p => string.Equals(p, "Fixed", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p, "Random", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Loại gói vé tháng phải là Fixed hoặc Random.");

        RuleFor(x => x.SlotId)
            .NotEmpty()
            .When(x => string.Equals(x.PlanType, "Fixed", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Gói vé tháng chỗ cố định bắt buộc phải chọn ô đỗ.");

        RuleFor(x => x.PlateNumber)
            .NotEmpty().WithMessage("Vui lòng nhập biển số xe.")
            .MaximumLength(20).WithMessage("Biển số xe tối đa 20 ký tự.");

        RuleFor(x => x.Months)
            .InclusiveBetween(1, 12).WithMessage("Số tháng đăng ký phải từ 1 đến 12 tháng.");

        RuleFor(x => x.StartDate)
            .Must(s => s >= DateTime.UtcNow.AddMinutes(-5))
            .WithMessage("Ngày bắt đầu vé tháng không được ở trong quá khứ.");
    }
}
