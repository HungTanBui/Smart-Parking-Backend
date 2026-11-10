using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.Reservations.Commands.CreatePendingReservation;

/// <summary>
/// Xử lý tạo lượt đặt chỗ tạm giữ 15 phút (Pending Reservation), tính toán 100% tiền phí gửi xe
/// và cập nhật ô đỗ sang trạng thái Reserved.
/// </summary>
public class CreatePendingReservationCommandHandler : IRequestHandler<CreatePendingReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly ILotPricingRepository _pricingRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="reservationRepository">Reservations.</param>
    /// <param name="slotRepository">Slots.</param>
    /// <param name="pricingRepository">Pricing policies.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="notifications">Best-effort notification sender, called after commit.</param>
    public CreatePendingReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotRepository slotRepository,
        ILotPricingRepository pricingRepository,
        IUnitOfWork unitOfWork,
        INotificationSender notifications)
    {
        _reservationRepository = reservationRepository;
        _slotRepository = slotRepository;
        _pricingRepository = pricingRepository;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
    }

    /// <summary>
    /// Thực thi kiểm tra nghiệp vụ, tính 100% chi phí gửi xe, giữ ô đỗ 15 phút và lưu Reservation.
    /// </summary>
    public async Task<ReservationDto> Handle(CreatePendingReservationCommand request, CancellationToken cancellationToken)
    {
        // 1. Kiểm tra xem người dùng có đang có lượt Pending Reservation nào chưa thanh toán hay không
        var hasActivePending = await _reservationRepository.HasActivePendingReservationAsync(request.UserId, cancellationToken);
        if (hasActivePending)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_ACTIVE_RESERVATION_EXISTS, ErrorCodes.CODE_ACTIVE_RESERVATION_EXISTS);
        }

        // A monthly booking keeps the slot 24/7 for a calendar month; the server owns that window so every check below covers it.
        if (request.IsMonthly)
        {
            request = request with { EndTime = request.StartTime.AddMonths(1) };
        }

        // 2. Tìm kiếm và kiểm tra ô đỗ xe
        var slotId = request.SlotId ?? await PickFreeSlotIdAsync(request, cancellationToken);
        var slot = await _slotRepository.GetByIdAsync(slotId, cancellationToken);
        if (slot == null)
        {
            throw new KeyNotFoundException(ErrorCodes.MSG_SLOT_NOT_FOUND);
        }

        if (slot.ParkingLotId != request.ParkingLotId)
        {
            throw new BusinessRuleException("Vị trí ô đỗ không thuộc bãi đỗ xe đã chọn.", ErrorCodes.CODE_BAD_REQUEST);
        }

        if (!slot.IsActive)
        {
            throw new BusinessRuleException("Vị trí ô đỗ hiện không hoạt động.", ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
        }

        if (slot.Floor?.Status == FloorStatus.Maintenance)
        {
            throw new BusinessRuleException("Tầng chứa ô đỗ đang trong trạng thái bảo trì.", ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
        }

        // 3. Kiểm tra tính khả dụng của ô đỗ (Anti-race condition)
        var now = DateTime.UtcNow;
        var isSlotCurrentlyHeld = slot.Status == SlotStatus.Reserved && slot.ReservedUntil.HasValue && slot.ReservedUntil.Value > now;
        // Only a booking that starts soon cares who is on the slot right now; later ones rely on the overlap check below.
        var startsSoon = SlotAvailability.StartsSoon(request.StartTime, now);
        if (slot.Status is SlotStatus.Maintenance or SlotStatus.Unavailable ||
            (startsSoon && (slot.Status != SlotStatus.Available || isSlotCurrentlyHeld)))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_SLOT_NOT_AVAILABLE, ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
        }

        if (await _reservationRepository.HasOverlappingReservationAsync(slot.Id, request.StartTime, request.EndTime, cancellationToken))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_SLOT_TIME_CONFLICT, ErrorCodes.CODE_SLOT_TIME_CONFLICT);
        }

        // 4. Lấy chính sách giá hiệu lực của bãi đỗ để tính 100% tiền phí
        var policy = await _pricingRepository.GetEffectiveAsync(request.ParkingLotId, now, cancellationToken);
        var pricingTerms = policy?.Terms ?? PricingTerms.Default;

        // 5. Tính toán 100% tiền gửi xe theo thời gian đặt chỗ
        var totalAmount = request.IsMonthly
            ? pricingTerms.MonthlyFee
            : ReservationFeeCalculator.Calculate(request.StartTime, request.EndTime, pricingTerms).TotalAmount;

        // 6. Tạo thực thể Reservation với thời gian giữ chỗ 15 phút
        var reservation = Reservation.CreatePending(
            request.ParkingLotId,
            slot.FloorId,
            slot.ZoneId,
            slot.Id,
            slot.SlotCode,
            request.UserId,
            request.PlateNumber,
            request.VehicleType ?? "car4",
            request.StartTime,
            request.EndTime,
            totalAmount,
            holdDurationMinutes: 15,
            bookingType: request.IsMonthly ? BookingType.Monthly : BookingType.Hourly);

        // 7. Cập nhật trạng thái ô đỗ sang Reserved
        if (startsSoon)
        {
            slot.MarkAsReserved(request.UserId, request.PlateNumber, reservation.HoldExpiresAt);
            await _slotRepository.UpdateAsync(slot, cancellationToken);
        }

        // 8. Lưu Reservation và xác nhận giao dịch qua UnitOfWork
        await _reservationRepository.AddAsync(reservation, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _notifications.SendAsync(ReservationNotifications.Created(reservation), cancellationToken);

        return ReservationDto.FromEntity(reservation, now);
    }

    private async Task<Guid> PickFreeSlotIdAsync(CreatePendingReservationCommand request, CancellationToken cancellationToken)
    {
        var free = await SlotAvailability.FindFreeSlotsAsync(
            _slotRepository, _reservationRepository, request.ParkingLotId, request.StartTime, request.EndTime, null, cancellationToken);

        return free.Count > 0
            ? free[0].Id
            : throw new BusinessRuleException(ErrorCodes.MSG_NO_SLOT_AVAILABLE, ErrorCodes.CODE_NO_SLOT_AVAILABLE);
    }
}

