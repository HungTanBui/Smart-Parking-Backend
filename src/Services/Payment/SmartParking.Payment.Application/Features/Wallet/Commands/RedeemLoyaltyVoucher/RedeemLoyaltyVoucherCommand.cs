using System.Security.Cryptography;
using FluentValidation;
using MediatR;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Domain.Services;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyVoucher;

/// <summary>
/// Command to redeem loyalty points into a discount parking voucher (5,000 / 10,000 / 20,000 VND).
/// </summary>
/// <param name="UserId">Authenticated user identifier.</param>
/// <param name="VoucherAmount">Requested fixed discount amount in VND (5000, 10000, or 20000).</param>
/// <param name="TierKey">Optional canonical package key (<c>VOUCHER_5K</c>, <c>VOUCHER_10K</c>, <c>VOUCHER_20K</c>).</param>
public sealed record RedeemLoyaltyVoucherCommand(
    Guid UserId,
    decimal? VoucherAmount = null,
    string? TierKey = null) : IRequest<RedeemLoyaltyVoucherResponseDto>;

/// <summary>
/// Validates <see cref="RedeemLoyaltyVoucherCommand"/> inputs against the loyalty voucher catalog.
/// </summary>
public class RedeemLoyaltyVoucherCommandValidator : AbstractValidator<RedeemLoyaltyVoucherCommand>
{
    /// <summary>
    /// Initializes validation rules for redeeming a loyalty voucher.
    /// </summary>
    public RedeemLoyaltyVoucherCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x)
            .Must(x => LoyaltyPolicyCalculator.ResolveVoucherPackage(x.VoucherAmount, x.TierKey) != null)
            .WithMessage("Gói voucher không hợp lệ. Vui lòng chọn mệnh giá 5.000 đ, 10.000 đ hoặc 20.000 đ.");
    }
}

/// <summary>
/// Handles redeeming loyalty points into a user-owned discount voucher atomically.
/// </summary>
public class RedeemLoyaltyVoucherCommandHandler : IRequestHandler<RedeemLoyaltyVoucherCommand, RedeemLoyaltyVoucherResponseDto>
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IWalletRepository _walletRepository;
    private readonly ILoyaltyRepository _loyaltyRepository;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Initializes a new instance of <see cref="RedeemLoyaltyVoucherCommandHandler"/>.
    /// </summary>
    /// <param name="walletRepository">Wallet repository.</param>
    /// <param name="loyaltyRepository">Loyalty repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    public RedeemLoyaltyVoucherCommandHandler(
        IWalletRepository walletRepository,
        ILoyaltyRepository loyaltyRepository,
        IUnitOfWork unitOfWork)
    {
        _walletRepository = walletRepository;
        _loyaltyRepository = loyaltyRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Deducts loyalty points, issues a parking discount voucher, and records the loyalty point ledger entry.
    /// </summary>
    /// <param name="request">Voucher redemption command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Issued voucher and updated loyalty point balances.</returns>
    public async Task<RedeemLoyaltyVoucherResponseDto> Handle(RedeemLoyaltyVoucherCommand request, CancellationToken cancellationToken)
    {
        var package = LoyaltyPolicyCalculator.ResolveVoucherPackage(request.VoucherAmount, request.TierKey);
        if (package == null)
        {
            throw new BadRequestException(
                "Gói voucher không hợp lệ. Vui lòng chọn mệnh giá 5.000 đ, 10.000 đ hoặc 20.000 đ.",
                "INVALID_LOYALTY_VOUCHER_PACKAGE");
        }

        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound, ErrorCodes.CODE_WALLET_NOT_FOUND);
        }

        if (wallet.Status != WalletStatus.Active)
        {
            throw new BadRequestException(PaymentMessages.WalletLocked, ErrorCodes.CODE_WALLET_LOCKED);
        }

        if (wallet.LoyaltyPoints < package.PointsCost)
        {
            throw new BadRequestException(
                $"Số điểm thưởng khả dụng không đủ ({wallet.LoyaltyPoints} điểm, cần {package.PointsCost} điểm).",
                "INSUFFICIENT_LOYALTY_POINTS");
        }

        wallet.RedeemPointsForVoucher(package.PointsCost);
        await _walletRepository.UpdateAsync(wallet, cancellationToken);

        var code = await GenerateUniqueCodeAsync(request.UserId, package.CodePrefix, cancellationToken);
        var voucher = LoyaltyVoucher.Create(
            walletId: wallet.Id,
            userId: request.UserId,
            code: code,
            title: package.Title,
            description: package.Description,
            discountAmount: package.DiscountAmountVnd,
            minOrderAmount: package.MinOrderAmountVnd,
            pointsCost: package.PointsCost,
            validityDays: package.ValidityDays);
        await _loyaltyRepository.AddVoucherAsync(voucher, cancellationToken);

        var ledgerDesc = $"Đổi {package.PointsCost} điểm lấy {package.Title} (Mã: {voucher.Code})";
        var loyaltyTx = LoyaltyTransaction.Create(
            walletId: wallet.Id,
            userId: request.UserId,
            transactionType: LoyaltyTransactionType.Redeem,
            pointsDelta: -package.PointsCost,
            balanceAfter: wallet.LoyaltyPoints,
            lifetimeBalanceAfter: wallet.LifetimeLoyaltyPoints,
            amountVnd: package.DiscountAmountVnd,
            description: ledgerDesc,
            referenceId: voucher.Code);
        await _loyaltyRepository.AddAsync(loyaltyTx, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new RedeemLoyaltyVoucherResponseDto(
            LoyaltyVoucherDto.FromEntity(voucher),
            package.PointsCost,
            wallet.LoyaltyPoints,
            wallet.LifetimeLoyaltyPoints,
            wallet.LoyaltyTier.ToString());
    }

    private async Task<string> GenerateUniqueCodeAsync(Guid userId, string prefix, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var suffix = RandomNumberGenerator.GetString(CodeAlphabet, 6);
            var candidate = $"{prefix}-{suffix}";
            var existing = await _loyaltyRepository.GetVoucherByCodeAsync(userId, candidate, cancellationToken);
            if (existing == null)
            {
                return candidate;
            }
        }

        return $"{prefix}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    }
}
