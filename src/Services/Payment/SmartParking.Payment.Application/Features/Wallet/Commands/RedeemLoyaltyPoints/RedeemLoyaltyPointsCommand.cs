using FluentValidation;
using MediatR;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Domain.Services;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyPoints;

/// <summary>
/// Command to redeem loyalty points into the user's SPACEIN wallet balance (100 points = 10,000 VND).
/// </summary>
/// <param name="UserId">Authenticated user identifier.</param>
/// <param name="Points">Number of points to redeem (minimum 100, multiple of 100).</param>
public sealed record RedeemLoyaltyPointsCommand(Guid UserId, int Points) : IRequest<RedeemLoyaltyPointsResponseDto>;

/// <summary>
/// Validates <see cref="RedeemLoyaltyPointsCommand"/> inputs.
/// </summary>
public class RedeemLoyaltyPointsCommandValidator : AbstractValidator<RedeemLoyaltyPointsCommand>
{
    /// <summary>
    /// Initializes validation rules for redeeming loyalty points.
    /// </summary>
    public RedeemLoyaltyPointsCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Points)
            .GreaterThanOrEqualTo(LoyaltyPolicyCalculator.MinimumRedeemPoints)
            .WithMessage($"Số điểm quy đổi tối thiểu là {LoyaltyPolicyCalculator.MinimumRedeemPoints} điểm.")
            .Must(p => p % LoyaltyPolicyCalculator.MinimumRedeemPoints == 0)
            .WithMessage($"Số điểm quy đổi phải là bội số của {LoyaltyPolicyCalculator.MinimumRedeemPoints}.");
    }
}

/// <summary>
/// Handles redeeming loyalty points into wallet balance atomically.
/// </summary>
public class RedeemLoyaltyPointsCommandHandler : IRequestHandler<RedeemLoyaltyPointsCommand, RedeemLoyaltyPointsResponseDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly ILoyaltyRepository _loyaltyRepository;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Initializes a new instance of <see cref="RedeemLoyaltyPointsCommandHandler"/>.
    /// </summary>
    /// <param name="walletRepository">Wallet repository.</param>
    /// <param name="loyaltyRepository">Loyalty repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    public RedeemLoyaltyPointsCommandHandler(
        IWalletRepository walletRepository,
        ILoyaltyRepository loyaltyRepository,
        IUnitOfWork unitOfWork)
    {
        _walletRepository = walletRepository;
        _loyaltyRepository = loyaltyRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Deducts loyalty points, credits the equivalent VND bonus to the wallet, and logs both ledgers.
    /// </summary>
    /// <param name="request">Redeem command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Redemption outcome DTO.</returns>
    public async Task<RedeemLoyaltyPointsResponseDto> Handle(RedeemLoyaltyPointsCommand request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound, ErrorCodes.CODE_WALLET_NOT_FOUND);
        }

        if (wallet.Status != WalletStatus.Active)
        {
            throw new BadRequestException(PaymentMessages.WalletLocked, ErrorCodes.CODE_WALLET_LOCKED);
        }

        if (wallet.LoyaltyPoints < request.Points)
        {
            throw new BadRequestException(
                $"Số điểm thưởng khả dụng không đủ ({wallet.LoyaltyPoints} điểm).",
                "INSUFFICIENT_LOYALTY_POINTS");
        }

        var bonusVnd = LoyaltyPolicyCalculator.CalculateRedeemAmountVnd(request.Points);
        var balanceBefore = wallet.Balance;

        wallet.RedeemLoyaltyPoints(request.Points);
        wallet.Deposit(bonusVnd);
        await _walletRepository.UpdateAsync(wallet, cancellationToken);

        var description = $"Đổi {request.Points} điểm thưởng nhận {bonusVnd:N0} VND vào ví";
        var referenceId = $"LOY_REDEEM_{DateTime.UtcNow:yyyyMMddHHmmss}_{Random.Shared.Next(1000, 9999)}";

        var walletTx = WalletTransaction.CreateTopup(
            walletId: wallet.Id,
            userId: request.UserId,
            amount: bonusVnd,
            balanceBefore: balanceBefore,
            description: description,
            referenceId: referenceId);
        await _walletRepository.AddTransactionAsync(walletTx, cancellationToken);

        var loyaltyTx = LoyaltyTransaction.Create(
            walletId: wallet.Id,
            userId: request.UserId,
            transactionType: LoyaltyTransactionType.Redeem,
            pointsDelta: -request.Points,
            balanceAfter: wallet.LoyaltyPoints,
            lifetimeBalanceAfter: wallet.LifetimeLoyaltyPoints,
            amountVnd: bonusVnd,
            description: description,
            referenceId: referenceId);
        await _loyaltyRepository.AddAsync(loyaltyTx, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new RedeemLoyaltyPointsResponseDto(
            request.Points,
            bonusVnd,
            wallet.LoyaltyPoints,
            wallet.LifetimeLoyaltyPoints,
            wallet.LoyaltyTier.ToString(),
            wallet.Balance);
    }
}
