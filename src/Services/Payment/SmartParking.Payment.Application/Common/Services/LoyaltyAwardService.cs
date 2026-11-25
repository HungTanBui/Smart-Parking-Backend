using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Domain.Services;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Awards loyalty points idempotently when eligible parking payments complete.
/// </summary>
public class LoyaltyAwardService : ILoyaltyAwardService
{
    private readonly IWalletRepository _walletRepository;
    private readonly ILoyaltyRepository _loyaltyRepository;
    private readonly ILogger<LoyaltyAwardService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="LoyaltyAwardService"/>.
    /// </summary>
    /// <param name="walletRepository">Wallet repository.</param>
    /// <param name="loyaltyRepository">Loyalty transaction repository.</param>
    /// <param name="logger">Logger.</param>
    public LoyaltyAwardService(
        IWalletRepository walletRepository,
        ILoyaltyRepository loyaltyRepository,
        ILogger<LoyaltyAwardService> logger)
    {
        _walletRepository = walletRepository;
        _loyaltyRepository = loyaltyRepository;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<int> AwardForPaymentAsync(PaymentTransaction payment, CancellationToken cancellationToken = default)
    {
        if (!payment.UserId.HasValue || payment.UserId.Value == Guid.Empty)
        {
            return 0;
        }

        if (!LoyaltyPolicyCalculator.IsEligiblePaymentType(payment.PaymentType))
        {
            return 0;
        }

        var referenceId = payment.Id.ToString();
        if (await _loyaltyRepository.ExistsByReferenceAsync(referenceId, LoyaltyTransactionType.Earn, cancellationToken))
        {
            return 0;
        }

        var wallet = await _walletRepository.GetByUserIdAsync(payment.UserId.Value, cancellationToken);
        if (wallet == null)
        {
            wallet = Wallet.Create(payment.UserId.Value);
            await _walletRepository.AddAsync(wallet, cancellationToken);
        }

        var points = LoyaltyPolicyCalculator.CalculateEarnedPoints(
            payment.Amount,
            wallet.LoyaltyTier,
            payment.PaymentType);

        if (points <= 0)
        {
            return 0;
        }

        wallet.EarnLoyaltyPoints(points);
        await _walletRepository.UpdateAsync(wallet, cancellationToken);

        var description = string.IsNullOrWhiteSpace(payment.OrderInfo)
            ? $"Tích điểm thanh toán ({payment.Amount:N0} VND)"
            : $"Tích điểm: {payment.OrderInfo}";

        var loyaltyTx = LoyaltyTransaction.Create(
            wallet.Id,
            payment.UserId.Value,
            LoyaltyTransactionType.Earn,
            pointsDelta: points,
            balanceAfter: wallet.LoyaltyPoints,
            lifetimeBalanceAfter: wallet.LifetimeLoyaltyPoints,
            amountVnd: payment.Amount,
            description: description,
            referenceId: referenceId);

        await _loyaltyRepository.AddAsync(loyaltyTx, cancellationToken);

        _logger.LogInformation(
            "Awarded {Points} loyalty points to User={UserId} for Payment={PaymentId} (Tier={Tier}).",
            points, payment.UserId.Value, payment.Id, wallet.LoyaltyTier);

        return points;
    }
}
