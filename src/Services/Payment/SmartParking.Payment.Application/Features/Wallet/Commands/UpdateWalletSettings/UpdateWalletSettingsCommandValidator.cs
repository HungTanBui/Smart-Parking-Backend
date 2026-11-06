using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.UpdateWalletSettings;

public class UpdateWalletSettingsCommandValidator : AbstractValidator<UpdateWalletSettingsCommand>
{
    public UpdateWalletSettingsCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("UserId không được để trống.");

        RuleFor(x => x.LowBalanceAlertThreshold)
            .GreaterThanOrEqualTo(0).WithMessage("Ngưỡng cảnh báo số dư thấp phải lớn hơn hoặc bằng 0.");

        RuleFor(x => x.PinFreePaymentLimit)
            .GreaterThanOrEqualTo(0).WithMessage("Hạn mức thanh toán không cần PIN phải lớn hơn hoặc bằng 0.");

        RuleFor(x => x.DailySpendingLimit)
            .GreaterThanOrEqualTo(0).WithMessage("Hạn mức chi tiêu tối đa trong 1 ngày phải lớn hơn hoặc bằng 0.");
    }
}

