using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.CompleteReservation;
using Grpc.Core;
using MediatR;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationExtensionPayment;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Booking.API.Grpc;

/// <summary>
/// Implements the BookingGrpc service contract for internal inter-service communication.
/// </summary>
public class BookingGrpcService : BookingGrpc.BookingGrpcBase
{
    private readonly ISender _sender;
    private readonly ILogger<BookingGrpcService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="BookingGrpcService"/>.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="logger">Logger.</param>
    public BookingGrpcService(
        ISender sender,
        ILogger<BookingGrpcService> logger)
    {
        _sender = sender;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves booking details by reservation GUID ID for payment processing or verification.
    /// </summary>
    /// <param name="request">Request containing reservation_id.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Booking details response.</returns>
    public override async Task<GetBookingResponse> GetBookingById(
        GetBookingRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ReservationId, out var reservationId))
        {
            return new GetBookingResponse { Exists = false };
        }

        var entity = await _sender.Send(new GetBookingForGrpcQuery(reservationId), context.CancellationToken);
        if (entity == null)
        {
            return new GetBookingResponse { Exists = false };
        }

        var response = new GetBookingResponse
        {
            Exists = true,
            ReservationId = entity.ReservationId.ToString(),
            ReservationCode = entity.ReservationCode,
            UserId = entity.UserId.ToString(),
            ParkingLotId = entity.ParkingLotId.ToString(),
            SlotId = entity.SlotId.ToString(),
            SlotCode = entity.SlotCode,
            PlateNumber = entity.PlateNumber,
            Status = entity.Status,
            TotalAmount = entity.TotalAmount,
            IsHoldExpired = entity.IsHoldExpired,
            HoldExpiresAt = entity.HoldExpiresAt.ToString("o"),
            StartTime = entity.StartTime.ToString("o"),
            EndTime = entity.EndTime.ToString("o"),
            CancelledAt = entity.CancelledAt?.ToString("o") ?? string.Empty,
            CancellationRefundPercent = entity.CancellationRefundPercent ?? 0,
            HasCancellationRefundPercent = entity.CancellationRefundPercent.HasValue,
            OrderKind = entity.OrderKind ?? "Reservation",
            ConfirmedPaymentTransactionId = entity.ConfirmedPaymentTransactionId?.ToString() ?? string.Empty,
            BookingType = entity.BookingType ?? "Hourly",
            IsExtensionOrder = entity.IsExtensionOrder,
            ExtensionAmount = entity.ExtensionAmount,
            PaidEndTime = entity.PaidEndTime?.ToString("o") ?? string.Empty
        };

        if (entity.ExtensionIds != null)
        {
            foreach (var extensionId in entity.ExtensionIds)
            {
                response.ExtensionIds.Add(extensionId.ToString());
            }
        }

        return response;
    }

    /// <summary>
    /// Confirms a reservation or monthly subscription order upon payment receipt via internal gRPC call from Payment Service.
    /// </summary>
    /// <param name="request">Confirmation request.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Confirmation outcome response.</returns>
    public override async Task<ConfirmBookingResponse> ConfirmBooking(
        ConfirmBookingRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ReservationId, out var reservationId))
        {
            return new ConfirmBookingResponse { Success = false, Message = "Mã đặt chỗ không hợp lệ." };
        }

        // Only BookingDeposit, BookingExtension, or MonthlySubscription may confirm, and handlers verify evidence and exact amount (F5).
        var paymentType = request.PaymentType?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(paymentType)
            && !string.Equals(paymentType, "BookingDeposit", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(paymentType, "BookingExtension", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(paymentType, "MonthlySubscription", StringComparison.OrdinalIgnoreCase))
        {
            return new ConfirmBookingResponse { Success = false, Message = "Loại thanh toán không dùng để xác nhận đặt chỗ." };
        }

        Guid? paymentTxId = Guid.TryParse(request.PaymentTransactionId, out var parsedTxId) ? parsedTxId : null;
        long? paidAmount = request.Amount > 0 ? request.Amount : null;

        try
        {
            if (string.Equals(paymentType, "BookingExtension", StringComparison.OrdinalIgnoreCase))
            {
                await _sender.Send(
                    new ConfirmReservationExtensionByGrpcCommand(
                        reservationId,
                        paidAmount,
                        paymentTxId),
                    context.CancellationToken);

                return new ConfirmBookingResponse
                {
                    Success = true,
                    Message = "Xác nhận thanh toán gia hạn đặt chỗ thành công."
                };
            }

            if (string.Equals(paymentType, "MonthlySubscription", StringComparison.OrdinalIgnoreCase))
            {
                await _sender.Send(
                    new ConfirmSubscriptionOrderCommand(
                        reservationId,
                        paidAmount,
                        paymentTxId),
                    context.CancellationToken);

                return new ConfirmBookingResponse
                {
                    Success = true,
                    Message = "Xác nhận thanh toán vé tháng thành công."
                };
            }

            try
            {
                await _sender.Send(
                    new ConfirmReservationCommand(
                        reservationId,
                        paidAmount,
                        paymentTxId,
                        string.IsNullOrEmpty(paymentType) ? "BookingDeposit" : paymentType),
                    context.CancellationToken);

                return new ConfirmBookingResponse
                {
                    Success = true,
                    Message = "Xác nhận đặt chỗ thành công."
                };
            }
            catch (NotFoundException) when (string.IsNullOrEmpty(paymentType))
            {
                await _sender.Send(
                    new ConfirmSubscriptionOrderCommand(
                        reservationId,
                        paidAmount,
                        paymentTxId),
                    context.CancellationToken);

                return new ConfirmBookingResponse
                {
                    Success = true,
                    Message = "Xác nhận thanh toán vé tháng thành công."
                };
            }
        }
        catch (ServiceUnavailableException ex)
        {
            _logger.LogWarning(ex, "Transient dependency error confirming reservation {ReservationId} via gRPC", reservationId);
            throw new RpcException(new Status(StatusCode.Unavailable, ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to confirm reservation {ReservationId} via gRPC", reservationId);
            return new ConfirmBookingResponse
            {
                Success = false,
                Message = ex.Message
            };
        }
    }

    /// <summary>
    /// Checks whether an active confirmed booking exists for a vehicle plate upon entry check-in.
    /// </summary>
    /// <param name="request">Request containing license plate and lot ID.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Active booking response.</returns>
    public override async Task<CheckActiveBookingResponse> CheckActiveBookingForCheckIn(
        CheckActiveBookingRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.PlateNumber) || !Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            return new CheckActiveBookingResponse { HasActiveBooking = false };
        }

        DateTime? atUtc = DateTime.TryParse(
            request.AtUtc,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
            out var parsedAt)
            ? parsedAt
            : null;

        DateTime? untilUtc = DateTime.TryParse(
            request.UntilUtc,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
            out var parsedUntil)
            ? parsedUntil
            : null;

        var booking = await _sender.Send(
            new CheckActiveBookingForCheckInQuery(request.PlateNumber, lotId, atUtc, untilUtc),
            context.CancellationToken);

        if (booking == null)
        {
            return new CheckActiveBookingResponse { HasActiveBooking = false };
        }

        return new CheckActiveBookingResponse
        {
            HasActiveBooking = true,
            ReservationId = booking.ReservationId.ToString(),
            SlotId = booking.SlotId.ToString(),
            SlotCode = booking.SlotCode,
            UserId = booking.UserId.ToString(),
            StartTime = booking.StartTime.ToString("o"),
            EndTime = booking.EndTime.ToString("o"),
            TotalAmount = booking.TotalAmount,
            ReservationCode = booking.ReservationCode ?? string.Empty,
            BookingType = booking.BookingType,
            SegmentedPricing = booking.SegmentedPricing,
            PaidEndTime = booking.PaidEndTime?.ToString("o") ?? string.Empty
        };
    }

    /// <summary>
    /// Says why a plate has no booking to enter a lot with now (another lot, too early, used, ended, not paid), so
    /// the gate staff can tell the driver. Empty reason when the plate has no booking near now.
    /// </summary>
    /// <param name="request">Plate, lot and optional arrival time.</param>
    /// <param name="context">gRPC call context.</param>
    /// <returns>The reason and its Vietnamese message.</returns>
    public override async Task<ExplainNoBookingResponse> ExplainNoBookingForEntry(
        CheckActiveBookingRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.PlateNumber) || !Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            return new ExplainNoBookingResponse();
        }

        DateTime? atUtc = DateTime.TryParse(
            request.AtUtc,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
            out var parsedAt)
            ? parsedAt
            : null;

        var reason = await _sender.Send(new ExplainNoBookingForEntryQuery(request.PlateNumber, lotId, atUtc), context.CancellationToken);
        return new ExplainNoBookingResponse
        {
            Reason = reason.Reason,
            Message = reason.Message,
            ReservationId = reason.ReservationId?.ToString() ?? string.Empty,
            ReservationCode = reason.ReservationCode ?? string.Empty,
            SlotId = reason.SlotId?.ToString() ?? string.Empty,
            SlotCode = reason.SlotCode ?? string.Empty,
            BookingType = reason.BookingType ?? string.Empty,
            StartTime = reason.StartTimeUtc is { } st
                ? DateTime.SpecifyKind(st, DateTimeKind.Utc).ToString("o")
                : string.Empty
        };
    }

    /// <summary>
    /// Checks whether a vehicle plate currently has an active (unexpired Pending or Confirmed) reservation.
    /// </summary>
    public override async Task<HasActiveBookingByPlateResponse> HasActiveBookingByPlate(
        HasActiveBookingByPlateRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.PlateNumber))
        {
            return new HasActiveBookingByPlateResponse { HasActiveBooking = false };
        }

        var hasActive = await _sender.Send(
            new HasActiveBookingByPlateQuery(request.PlateNumber),
            context.CancellationToken);

        return new HasActiveBookingByPlateResponse { HasActiveBooking = hasActive };
    }

    /// <summary>
    /// Marks a prepaid reservation used after the first check-out that consumed it (F2). Called by Session.
    /// </summary>
    /// <param name="request">Reservation and session ids.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Outcome response.</returns>
    public override async Task<CompleteReservationResponse> CompleteReservation(
        CompleteReservationRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ReservationId, out var reservationId))
        {
            return new CompleteReservationResponse { Success = false, Message = "Mã đặt chỗ không hợp lệ." };
        }

        try
        {
            await _sender.Send(new CompleteReservationCommand(reservationId), context.CancellationToken);
            return new CompleteReservationResponse { Success = true, Message = "Đã hoàn tất lượt đặt chỗ." };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to complete reservation {ReservationId} for session {SessionId}", reservationId, request.SessionId);
            return new CompleteReservationResponse { Success = false, Message = ex.Message };
        }
    }

    /// <summary>
    /// Returns live Confirmed and unexpired Pending slot bookings for a parking lot so the Parking dashboard can reconcile slot statuses.
    /// </summary>
    /// <param name="request">Lot identifier and optional evaluation timestamp in UTC ISO-8601 format.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>Snapshot of live slot bookings for the requested parking lot.</returns>
    public override async Task<GetLotLiveSlotBookingsResponse> GetLotLiveSlotBookings(
        GetLotLiveSlotBookingsRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            return new GetLotLiveSlotBookingsResponse();
        }

        var asOfUtc = DateTime.TryParse(
                request.AsOfUtc,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
                out var parsedUtc)
            ? parsedUtc
            : DateTime.UtcNow;

        var items = await _sender.Send(new GetLotLiveSlotBookingsForGrpcQuery(lotId, asOfUtc), context.CancellationToken);
        var response = new GetLotLiveSlotBookingsResponse();
        foreach (var item in items)
        {
            response.Bookings.Add(new LiveSlotBookingItem
            {
                SlotId = item.SlotId.ToString(),
                Status = item.Status,
                StartTimeUtc = item.StartTimeUtc.ToString("O"),
                EndTimeUtc = item.EndTimeUtc.ToString("O"),
                HoldExpiresAtUtc = item.HoldExpiresAtUtc.ToString("O")
            });
        }

        return response;
    }

    /// <summary>
    /// Returns all reservation, subscription, and subscription-order references belonging to a parking lot for payment revenue attribution.
    /// </summary>
    /// <param name="request">Lot identifier request.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>Reference IDs and enriched metadata associated with the parking lot.</returns>
    public override async Task<GetLotOrderReferencesResponse> GetLotOrderReferences(
        GetLotOrderReferencesRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            return new GetLotOrderReferencesResponse();
        }

        var items = await _sender.Send(new GetLotOrderReferencesForGrpcQuery(lotId), context.CancellationToken);
        var response = new GetLotOrderReferencesResponse();
        foreach (var item in items)
        {
            response.ReferenceIds.Add(item.ReferenceId);
            response.Items.Add(new LotOrderReferenceDetail
            {
                ReferenceId = item.ReferenceId,
                PlateNumber = item.PlateNumber,
                VehicleType = item.VehicleType,
                TransactionType = item.TransactionType
            });
        }

        return response;
    }
}
