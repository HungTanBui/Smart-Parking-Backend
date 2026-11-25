using MediatR;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.Payments.Commands.RecordCashPayment;

/// <summary>
/// Command for a staff member, manager or admin to record cash taken at a lot for a booking deposit or a session fee.
/// </summary>
/// <param name="OrderReferenceId">Booking id (BookingDeposit) or parking session id (SessionFee).</param>
/// <param name="PaymentType">BookingDeposit or SessionFee.</param>
/// <param name="Amount">Cash received in VND.</param>
/// <param name="LotId">Parking lot where the cash was taken.</param>
/// <param name="StaffUserId">Caller who records the payment.</param>
/// <param name="IsAdmin">Caller has the Admin role.</param>
/// <param name="IsManager">Caller has the Manager role.</param>
/// <param name="IsStaff">Caller has the Staff role.</param>
/// <param name="Note">Optional free-text note.</param>
public record RecordCashPaymentCommand(
    string OrderReferenceId,
    PaymentType PaymentType,
    decimal Amount,
    Guid LotId,
    Guid StaffUserId,
    bool IsAdmin,
    bool IsManager,
    bool IsStaff,
    string? Note = null) : IRequest<RecordCashPaymentResponseDto>;

/// <summary>
/// Result of recording a cash payment. A receipt is issued separately through the receipts endpoint with this PaymentId.
/// </summary>
public record RecordCashPaymentResponseDto(
    Guid PaymentId,
    string TransactionReference,
    string OrderReferenceId,
    PaymentType PaymentType,
    decimal Amount,
    string Status,
    DateTime PaidAt,
    Guid RecordedBy);
