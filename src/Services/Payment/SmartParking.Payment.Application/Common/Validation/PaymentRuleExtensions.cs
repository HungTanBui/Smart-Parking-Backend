using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Interfaces;

namespace SmartParking.Payment.Application.Common.Validation;

/// <summary>
/// Shared FluentValidation rules for money amounts and gateway redirect URLs.
/// </summary>
public static class PaymentRuleExtensions
{
    /// <summary>
    /// Upper bound for a single payment, top-up or transfer (VND).
    /// </summary>
    public const decimal MaxAmount = 1_000_000_000m;

    /// <summary>
    /// Minimum amount for gateway checkout links (VND).
    /// </summary>
    public const decimal MinGatewayAmount = 5_000m;

    /// <summary>
    /// Requires a whole VND amount between <paramref name="minimum"/> and <see cref="MaxAmount"/>.
    /// </summary>
    /// <typeparam name="T">The validated object type.</typeparam>
    /// <param name="rule">The amount rule.</param>
    /// <param name="minimum">Minimum accepted amount.</param>
    /// <param name="minimumMessage">Message shown when the amount is below the minimum.</param>
    /// <returns>The rule builder options.</returns>
    public static IRuleBuilderOptions<T, decimal> MustBeVndAmount<T>(
        this IRuleBuilder<T, decimal> rule,
        decimal minimum,
        string minimumMessage)
    {
        return rule
            .GreaterThanOrEqualTo(minimum).WithMessage(minimumMessage)
            .LessThanOrEqualTo(MaxAmount).WithMessage(PaymentMessages.AmountTooLarge)
            // Gateways charge whole VND only; a fractional amount would be stored but never paid.
            .Must(amount => amount % 1 == 0).WithMessage(PaymentMessages.AmountMustBeWholeNumber);
    }

    /// <summary>
    /// Requires the URL to be empty or to point at an allowed front-end origin.
    /// </summary>
    /// <typeparam name="T">The validated object type.</typeparam>
    /// <param name="rule">The URL rule.</param>
    /// <param name="policy">The return URL policy.</param>
    /// <returns>The rule builder options.</returns>
    public static IRuleBuilderOptions<T, string?> MustBeAllowedReturnUrl<T>(
        this IRuleBuilder<T, string?> rule,
        IReturnUrlPolicy policy)
    {
        return rule
            .Must(policy.IsAllowed)
            .WithMessage(PaymentMessages.ReturnUrlNotAllowed)
            .WithErrorCode(ErrorCodes.CODE_RETURN_URL_NOT_ALLOWED);
    }
}
