using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Reservations.Commands.CancelReservation;

/// <summary>
/// Lệnh hủy lượt giữ chỗ/đặt chỗ chủ động theo quy tắc nghiệp vụ US-4.3.
/// Hỗ trợ tìm kiếm theo GUID hoặc ReservationCode.
/// </summary>
public record CancelReservationCommand : IRequest<CancelReservationResult>
{
    public string BookingId { get; init; }
    public Guid? ReservationId { get; init; }
    public Guid UserId { get; init; }
    public string? Reason { get; init; }
    public bool IsStaffOrAdmin { get; init; }
    public DateTime? NowUtc { get; init; }

    /// <summary>
    /// Khởi tạo lệnh với Reservation ID dạng GUID (tương thích ngược).
    /// </summary>
    public CancelReservationCommand(
        Guid reservationId,
        Guid userId,
        bool isStaffOrAdmin = false,
        string? reason = null,
        DateTime? nowUtc = null)
    {
        ReservationId = reservationId;
        BookingId = reservationId.ToString();
        UserId = userId;
        IsStaffOrAdmin = isStaffOrAdmin;
        Reason = reason;
        NowUtc = nowUtc;
    }

    /// <summary>
    /// Khởi tạo lệnh với Booking ID dạng chuỗi (GUID hoặc ReservationCode).
    /// </summary>
    public CancelReservationCommand(
        string bookingId,
        Guid userId,
        string? reason = null,
        bool isStaffOrAdmin = false,
        DateTime? nowUtc = null)
    {
        BookingId = bookingId ?? string.Empty;
        if (Guid.TryParse(bookingId, out var parsed))
        {
            ReservationId = parsed;
        }
        UserId = userId;
        Reason = reason;
        IsStaffOrAdmin = isStaffOrAdmin;
        NowUtc = nowUtc;
    }
}

/// <summary>
/// Xử lý hủy lượt giữ chỗ, tính toán hoàn tiền và giải phóng ô đỗ về Available.
/// </summary>
public class CancelReservationCommandHandler : IRequestHandler<CancelReservationCommand, CancelReservationResult>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBookingTimeoutService? _timeoutService;

    public CancelReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork,
        IBookingTimeoutService? timeoutService = null)
    {
        _reservationRepository = reservationRepository;
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _timeoutService = timeoutService;
    }

    /// <summary>
    /// Thực thi kiểm tra quyền sở hữu, thời gian hủy so với giờ bắt đầu, cập nhật trạng thái Cancelled và giải phóng ô đỗ.
    /// </summary>
    public async Task<CancelReservationResult> Handle(CancelReservationCommand request, CancellationToken cancellationToken)
    {
        // 1. Tìm lượt đặt chỗ theo GUID hoặc ReservationCode
        var reservation = request.ReservationId.HasValue
            ? await _reservationRepository.GetByIdAsync(request.ReservationId.Value, cancellationToken)
            : null;

        if (reservation == null && !string.IsNullOrWhiteSpace(request.BookingId))
        {
            reservation = await _reservationRepository.GetByCodeAsync(request.BookingId, cancellationToken);
            if (reservation == null && Guid.TryParse(request.BookingId, out var parsedId))
            {
                reservation = await _reservationRepository.GetByIdAsync(parsedId, cancellationToken);
            }
        }

        if (reservation == null)
        {
            throw new KeyNotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND);
        }

        // 2. Kiểm tra quyền hạn (chỉ chủ sở hữu hoặc Staff/Admin mới được hủy)
        if (reservation.UserId != request.UserId && !request.IsStaffOrAdmin)
        {
            throw new UnauthorizedException("Bạn không có quyền thao tác trên lượt đặt chỗ này.", ErrorCodes.CODE_FORBIDDEN);
        }

        // 3. Kiểm tra trạng thái hiện tại
        if (reservation.Status == ReservationStatus.Cancelled)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_ALREADY_CANCELLED, ErrorCodes.CODE_RESERVATION_ALREADY_CANCELLED);
        }

        if (reservation.Status == ReservationStatus.Expired)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_EXPIRED, ErrorCodes.CODE_RESERVATION_EXPIRED);
        }

        if (reservation.Status == ReservationStatus.Completed)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_ALREADY_COMPLETED, ErrorCodes.CODE_RESERVATION_ALREADY_COMPLETED);
        }

        if (reservation.Status != ReservationStatus.Pending && reservation.Status != ReservationStatus.Confirmed)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_CANNOT_BE_CANCELLED, ErrorCodes.CODE_RESERVATION_CANNOT_BE_CANCELLED);
        }

        // 4. Áp dụng quy tắc hoàn tiền theo US-4.3
        var now = request.NowUtc ?? DateTime.UtcNow;
        if (now >= reservation.EndTime)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_RESERVATION_TIME_PASSED, ErrorCodes.CODE_RESERVATION_TIME_PASSED);
        }

        string refundStatus;
        long refundAmount;
        string message;

        if (reservation.Status == ReservationStatus.Pending)
        {
            // Trạng thái chờ thanh toán -> Hủy chủ động, không hoàn tiền (do chưa thanh toán)
            refundStatus = "NO_REFUND";
            refundAmount = 0;
            message = ErrorCodes.MSG_RESERVATION_CANCELLED;
        }
        else
        {
            // Trạng thái Confirmed (đã thanh toán 100%)
            var timeUntilStart = reservation.StartTime - now;

            if (timeUntilStart > TimeSpan.FromHours(1))
            {
                // Hủy trước giờ khởi hành > 1 giờ: Hoàn tiền 100%
                refundStatus = "FULL_REFUND";
                refundAmount = reservation.TotalAmount;
                message = ErrorCodes.MSG_RESERVATION_CANCEL_FULL_REFUND;
            }
            else
            {
                // Hủy trước giờ khởi hành <= 1 giờ: Không hoàn tiền
                refundStatus = "NO_REFUND";
                refundAmount = 0;
                message = ErrorCodes.MSG_RESERVATION_CANCEL_NO_REFUND;
            }
        }

        // 5. Cập nhật thực thể Reservation sang trạng thái Cancelled
        reservation.MarkAsCancelled(
            reason: request.Reason,
            refundStatus: refundStatus,
            refundAmount: refundAmount,
            cancelledAt: now);

        _reservationRepository.Update(reservation);

        // 6. Giải phóng ô đỗ nếu ô vẫn đang được giữ bởi lượt đặt chỗ này
        var slot = await _slotRepository.GetByIdAsync(reservation.SlotId, cancellationToken);
        if (slot != null && slot.Status == SlotStatus.Reserved && slot.ReservedByUserId == reservation.UserId)
        {
            slot.MarkAsAvailable();
            await _slotRepository.UpdateAsync(slot, cancellationToken);
        }

        // 7. Xóa key timeout trong Redis (nếu có)
        if (_timeoutService != null)
        {
            await _timeoutService.ClearTimeoutAsync(reservation.Id, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var bookingCode = string.IsNullOrWhiteSpace(reservation.ReservationCode)
            ? reservation.Id.ToString()
            : reservation.ReservationCode;

        var responseData = new CancelReservationResponseData
        {
            BookingId = bookingCode,
            Status = "CANCELLED",
            RefundStatus = refundStatus,
            RefundAmount = refundAmount,
            CancelledAt = reservation.CancelledAt ?? now
        };

        return new CancelReservationResult(
            Data: responseData,
            Message: message,
            SlotId: reservation.SlotId,
            FloorId: reservation.FloorId,
            Reservation: ReservationDto.FromEntity(reservation, now));
    }
}
