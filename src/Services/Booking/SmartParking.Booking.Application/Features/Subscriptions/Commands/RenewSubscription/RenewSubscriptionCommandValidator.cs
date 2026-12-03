using FluentValidation;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.RenewSubscription;

/// <summary>
/// Validates <see cref="RenewSubscriptionCommand"/> inputs.
/// </summary>
public class RenewSubscriptionCommandValidator : AbstractValidator<RenewSubscriptionCommand>
{
    /// <summary>
    /// Initializes validation rules for renewing a monthly subscription.
    /// </summary>
    public RenewSubscriptionCommandValidator()
    {
        RuleFor(x => x.SubscriptionId)
            .NotEmpty().WithMessage("Mã vé tháng không hợp lệ.");

        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("Người dùng không hợp lệ.");

        RuleFor(x => x.Months)
            .InclusiveBetween(1, 12).WithMessage("Số tháng gia hạn phải từ 1 đến 12 tháng.");
    }
}
