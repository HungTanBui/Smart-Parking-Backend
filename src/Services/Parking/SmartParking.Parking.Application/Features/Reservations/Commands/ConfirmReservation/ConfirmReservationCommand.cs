using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservation;

/// <summary>
/// Lệnh xác nhận thanh toán thành công cho một lượt đặt chỗ Pending.
/// Only Payment Service sends it (gRPC ConfirmReservation, after it has taken the money from the wallet); the public
/// REST route that let a customer confirm without paying was removed, so there is no caller to check here.
/// </summary>
/// <param name="ReservationId">ID lượt đặt chỗ.</param>
public record ConfirmReservationCommand(Guid ReservationId) : IRequest<ReservationDto>;

/// <summary>
/// Xử lý xác nhận thanh toán lượt đặt chỗ, chuyển trạng thái sang Confirmed và gia hạn giữ ô đỗ tới EndTime.
/// </summary>
public class ConfirmReservationCommandHandler : IRequestHandler<ConfirmReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;

    public ConfirmReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork)
    {
        _reservationRepository = reservationRepository;
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Thực thi kiểm tra nghiệp vụ, xác nhận đặt chỗ và gia hạn giữ ô đỗ.
    /// </summary>
    public async Task<ReservationDto> Handle(ConfirmReservationCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null)
        {
            throw new KeyNotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND);
        }

        if (reservation.Status != ReservationStatus.Pending)
        {
            throw new BusinessRuleException(
                $"Chỉ có thể xác nhận lượt đặt chỗ ở trạng thái Pending (hiện tại: {reservation.Status}).",
                ErrorCodes.CODE_BAD_REQUEST);
        }

        var now = DateTime.UtcNow;
        if (reservation.IsHoldExpired(now))
        {
            throw new BusinessRuleException(
                "Lượt đặt chỗ đã quá hạn tạm giữ 15 phút và không thể xác nhận.",
                ErrorCodes.CODE_BAD_REQUEST);
        }

        // Same rule as /confirm-payment: only a slot this booking already holds stays Reserved until EndTime, so a
        // booking for later does not lock the slot now and an occupied slot is never overwritten (N12).
        if (!await PaymentCheck.TryConfirmAsync(reservation, _reservationRepository, _slotRepository, cancellationToken))
        {
            // Unreachable while the lapsed-hold check above runs first; kept so a future change cannot confirm silently.
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_EXPIRED_PAID, ErrorCodes.CODE_RESERVATION_EXPIRED_PAID);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ReservationDto.FromEntity(reservation, now);
    }
}

