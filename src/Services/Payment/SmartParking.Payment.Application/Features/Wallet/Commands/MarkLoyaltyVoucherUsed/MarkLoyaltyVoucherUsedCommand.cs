using MediatR;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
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

    /// <summary>
    /// Initializes a new instance of <see cref="MarkLoyaltyVoucherUsedCommandHandler"/>.
    /// </summary>
    /// <param name="loyaltyRepository">Loyalty repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    public MarkLoyaltyVoucherUsedCommandHandler(ILoyaltyRepository loyaltyRepository, IUnitOfWork unitOfWork)
    {
        _loyaltyRepository = loyaltyRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Marks the matching voucher as used and persists the state change.
    /// </summary>
    /// <param name="request">Command request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated voucher DTO.</returns>
    public async Task<LoyaltyVoucherDto> Handle(MarkLoyaltyVoucherUsedCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            throw new BadRequestException("Mã voucher không hợp lệ.", "INVALID_VOUCHER_CODE");
        }

        var voucher = await _loyaltyRepository.GetVoucherByCodeAsync(request.UserId, request.Code, cancellationToken);
        if (voucher == null)
        {
            throw new NotFoundException("Không tìm thấy voucher trong tài khoản.", "VOUCHER_NOT_FOUND");
        }

        try
        {
            voucher.MarkAsUsed(request.ReferenceId);
        }
        catch (InvalidOperationException ex)
        {
            throw new BadRequestException(ex.Message, "VOUCHER_EXPIRED");
        }

        _loyaltyRepository.UpdateVoucher(voucher);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return LoyaltyVoucherDto.FromEntity(voucher);
    }
}
