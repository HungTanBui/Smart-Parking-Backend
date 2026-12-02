using MediatR;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.AuthorizeVehicleAutoPayment;

/// <summary>Confirms the wallet holder's consent to automatic vehicle payments.</summary>
public sealed record AuthorizeVehicleAutoPaymentCommand(Guid UserId, string Pin) : IRequest<string>;

/// <summary>Applies the shared balance threshold to authorization and subsequent charges.</summary>
public static class VehicleAutoPaymentPolicy
{
    public const decimal MinimumBalance = 50_000;

    /// <summary>Checks whether the wallet is usable for automatic vehicle payments.</summary>
    /// <param name="wallet">The vehicle owner's wallet.</param>
    /// <returns>True when the wallet is active, PIN protected, and meets the minimum balance.</returns>
    public static bool IsEligible(Domain.Entities.Wallet? wallet) =>
        wallet is { Status: WalletStatus.Active, HasPin: true, Balance: >= MinimumBalance };

    /// <summary>Checks the shared eligibility rules for estimated and final session fees.</summary>
    /// <param name="wallet">The vehicle owner's wallet.</param>
    /// <param name="amount">The full remaining fee in VND.</param>
    /// <param name="wallets">Wallet ledger used to read daily spending.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the wallet meets the minimum balance, full fee and daily limit.</returns>
    public static async Task<bool> CanCoverFeeAsync(
        Domain.Entities.Wallet wallet, decimal amount, IWalletRepository wallets, CancellationToken cancellationToken)
    {
        if (amount <= 0 || !IsEligible(wallet) || wallet.Balance < amount) return false;
        if (wallet.DailySpendingLimit <= 0) return true;

        var spent = await wallets.GetDailySpentAmountAsync(wallet.Id, DateTime.UtcNow.Date, cancellationToken);
        return spent + amount <= wallet.DailySpendingLimit;
    }
}

/// <summary>Verifies consent using the wallet's existing PIN lockout counter.</summary>
public sealed class AuthorizeVehicleAutoPaymentHandler(
    IWalletRepository wallets,
    IUnitOfWork unitOfWork,
    IPinHasher pinHasher) : IRequestHandler<AuthorizeVehicleAutoPaymentCommand, string>
{
    /// <summary>Verifies wallet eligibility and the submitted PIN without moving funds.</summary>
    /// <param name="request">The authenticated owner's authorization request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An empty string on success, or a message explaining why activation failed.</returns>
    public async Task<string> Handle(AuthorizeVehicleAutoPaymentCommand request, CancellationToken cancellationToken)
    {
        var wallet = await wallets.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet is not { HasPin: true })
            return "Cần kích hoạt và đặt mã PIN ví SPACEIN để bật Auto-pay.";
        if (wallet.Status != WalletStatus.Active)
            return "Ví SPACEIN đang bị khóa.";
        if (!VehicleAutoPaymentPolicy.IsEligible(wallet))
            return "Cần ít nhất 50.000 ₫ trong ví SPACEIN để bật Auto-pay.";
        if (request.Pin.Length != 6 || request.Pin.Any(c => c is < '0' or > '9'))
            return "Nhập mã PIN ví SPACEIN gồm 6 chữ số.";

        var valid = pinHasher.VerifyPin(request.Pin, wallet.PinHash!);
        if (!valid)
            wallet.RecordFailedPinAttempt();
        else if (wallet.FailedPinAttempts == 0)
            return string.Empty;
        else
            wallet.ResetFailedPinAttempts();

        await wallets.UpdateAsync(wallet, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (valid)
            return string.Empty;
        return wallet.Status == WalletStatus.Locked
            ? "Ví SPACEIN đã bị khóa do nhập sai mã PIN quá nhiều lần."
            : $"Mã PIN không chính xác. Bạn còn {5 - wallet.FailedPinAttempts} lần thử.";
    }
}
