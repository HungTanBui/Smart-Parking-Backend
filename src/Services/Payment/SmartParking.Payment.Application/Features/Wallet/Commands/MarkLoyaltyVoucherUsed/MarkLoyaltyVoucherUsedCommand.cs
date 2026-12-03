using MediatR;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.MarkLoyaltyVoucherUsed;

/// <summary>
/// Marks a user-owned loyalty voucher as used when applied to a booking checkout.
/// </summary>
/// <param name="UserId">Authenticated user identifier.</param>
/// <param name="Code">Voucher code.</param>
/// <param name="ReferenceId">Optional booking or payment identifier.</param>
public sealed record MarkLoyaltyVoucherUsedCommand(
    Guid UserId,
    string Code,
    string? ReferenceId = null) : IRequest<LoyaltyVoucherDto>;

/// <summary>
/// Handles marking a loyalty voucher as consumed.
/// </summary>
public class MarkLoyaltyVoucherUsedCommandHandler : IRequestHandler<MarkLoyaltyVoucherUsedCommand, LoyaltyVoucherDto>
{
    private readonly ILoyaltyRepository _loyaltyRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="MarkLoyaltyVoucherUsedCommandHandler"/>.
    /// </summary>
    /// <param name="loyaltyRepository">Loyalty repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="timeProvider">Optional clock provider; defaults to <see cref="TimeProvider.System"/>.</param>
    public MarkLoyaltyVoucherUsedCommandHandler(
        ILoyaltyRepository loyaltyRepository,
        IUnitOfWork unitOfWork,
        TimeProvider? timeProvider = null)
    {
        _loyaltyRepository = loyaltyRepository;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Marks the matching voucher as used and persists the state change.
    /// </summary>
    /// <param name="request">Command request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated voucher DTO.</returns>
    /// <exception cref="BadRequestException">Thrown when the code is invalid or the voucher is already used or expired.</exception>
    /// <exception cref="NotFoundException">Thrown when no matching voucher is owned by the user.</exception>
    public async Task<LoyaltyVoucherDto> Handle(MarkLoyaltyVoucherUsedCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            throw new BadRequestException("Mã voucher không hợp lệ.", "INVALID_VOUCHER_CODE");
        }

        var voucher = await _loyaltyRepository.GetVoucherByCodeAsync(request.UserId, request.Code, cancellationToken);
        if (voucher == null || voucher.UserId != request.UserId)
        {
            throw new NotFoundException("Không tìm thấy voucher trong tài khoản.", "VOUCHER_NOT_FOUND");
        }

        if (voucher.Status == LoyaltyVoucherStatus.Used)
        {
            throw new BadRequestException("Voucher này đã được sử dụng.", "VOUCHER_ALREADY_USED");
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        try
        {
            voucher.MarkAsUsed(request.ReferenceId, nowUtc);
        }
        catch (InvalidOperationException ex)
        {
            var errorCode = voucher.Status == LoyaltyVoucherStatus.Used ? "VOUCHER_ALREADY_USED" : "VOUCHER_EXPIRED";
            throw new BadRequestException(ex.Message, errorCode);
        }

        _loyaltyRepository.UpdateVoucher(voucher);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return LoyaltyVoucherDto.FromEntity(voucher);
    }
}
