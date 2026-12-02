using Grpc.Core;
using MediatR;
using SmartParking.Payment.Application.Features.Payments.Commands.RecordSessionCashPayment;
using SmartParking.Payment.Application.Features.Payments.Commands.SettleReservationRefund;
using SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByBookingId;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentStatus;
using SmartParking.Payment.Application.Features.Wallet.Queries.ValidateLoyaltyVoucher;
using SmartParking.Payment.Application.Features.Wallet.Queries.CanAutoPaySessionFee;
using SmartParking.Payment.Application.Features.Wallet.Commands.AuthorizeVehicleAutoPayment;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Payment.API.Grpc;

/// <summary>
/// gRPC service exposing payment queries to other microservices.
/// </summary>
public class PaymentGrpcService : PaymentGrpc.PaymentGrpcBase
{
    private readonly ISender _sender;

    /// <summary>
    /// Initializes a new instance of PaymentGrpcService.
    /// </summary>
    /// <param name="sender">The MediatR sender.</param>
    public PaymentGrpcService(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Gets payment transaction details by booking/session/subscription order reference ID.
    /// </summary>
    /// <param name="request">Request containing booking_id and optional payment_type / payment_id filters.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Payment details response.</returns>
    public override async Task<GetPaymentByBookingIdResponse> GetPaymentByBookingId(
        GetPaymentByBookingIdRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.BookingId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "BookingId cannot be empty."));
        }

        var paymentType = string.IsNullOrWhiteSpace(request.PaymentType) ? null : request.PaymentType.Trim();
        Guid? paymentId = Guid.TryParse(request.PaymentId, out var parsedPaymentId) ? parsedPaymentId : null;

        var result = await _sender.Send(
            new GetPaymentByBookingIdQuery(request.BookingId.Trim(), paymentType, paymentId),
            context.CancellationToken);
        if (result == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Payment not found for BookingId '{request.BookingId}'."));
        }

        return new GetPaymentByBookingIdResponse
        {
            PaymentId = result.PaymentId.ToString(),
            BookingId = result.BookingId,
            Status = result.Status,
            Amount = (double)result.Amount,
            PaymentMethod = result.PaymentMethod,
            PaidAt = result.PaidAt?.ToString("o") ?? string.Empty,
            PaymentType = result.PaymentType
        };
    }

    /// <summary>
    /// Gets status of a payment transaction by payment ID or transaction reference.
    /// </summary>
    /// <param name="request">Request containing payment_id.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Payment status response.</returns>
    public override async Task<GetPaymentStatusResponse> GetPaymentStatus(
        GetPaymentStatusRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.PaymentId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "PaymentId cannot be empty."));
        }

        var query = request.PaymentId.Trim();
        var result = await _sender.Send(new GetPaymentStatusQuery(query), context.CancellationToken);
        if (result == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Payment transaction '{query}' not found."));
        }

        return new GetPaymentStatusResponse
        {
            PaymentId = result.PaymentId.ToString(),
            Status = result.Status,
            Message = result.Message
        };
    }

    /// <summary>
    /// Synchronously settles refundable deposits for a cancelled, expired, or double-paid reservation.
    /// </summary>
    /// <param name="request">Settlement request containing reservation ID, refund percent, and reason.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Settlement outcome broken down into wallet credit and counter cash refund amounts.</returns>
    public override async Task<SettleReservationRefundResponse> SettleReservationRefund(
        SettleReservationRefundRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ReservationId, out var reservationId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "ReservationId must be a valid GUID."));
        }

        var clampedPercent = Math.Clamp(request.RefundPercent, 0, 100);
        try
        {
            var result = await _sender.Send(
                new SettleReservationRefundCommand(reservationId, clampedPercent, request.Reason ?? string.Empty),
                context.CancellationToken);

            return new SettleReservationRefundResponse
            {
                RefundedAmount = (long)Math.Round(result.TotalRefunded, 0, MidpointRounding.AwayFromZero),
                WalletRefundedAmount = (long)Math.Round(result.WalletRefunded, 0, MidpointRounding.AwayFromZero),
                CashRefundQueuedAmount = (long)Math.Round(result.CashRefundQueued, 0, MidpointRounding.AwayFromZero),
                RefundChannel = result.RefundChannel
            };
        }
        catch (InvalidOperationException ex)
        {
            throw new RpcException(new Status(StatusCode.Unavailable, ex.Message));
        }
    }

    /// <summary>
    /// Computes net lot revenue metrics, payment method breakdown, and recent payments for a parking lot.
    /// </summary>
    /// <param name="request">Lot revenue request containing lot ID, optional UTC bounds, and recent row limit.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>Aggregated <see cref="GetLotRevenueResponse"/> for the parking lot.</returns>
    public override async Task<GetLotRevenueResponse> GetLotRevenue(
        GetLotRevenueRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "ParkingLotId must be a valid GUID."));
        }

        DateTime? fromUtc = ParseOptionalUtc(request.FromUtc);
        DateTime? toUtc = ParseOptionalUtc(request.ToUtc);

        var result = await _sender.Send(
            new GetLotRevenueQuery(
                lotId,
                fromUtc,
                toUtc,
                request.RecentLimit,
                request.ReferenceIds.Count > 0 ? request.ReferenceIds.ToList() : null),
            context.CancellationToken);

        var response = new GetLotRevenueResponse
        {
            TotalRevenue = result.TotalRevenue,
            MonthlyRevenue = result.MonthlyRevenue,
            DailyRevenue = result.DailyRevenue,
            RangeRevenue = result.RangeRevenue,
            TotalRefunded = result.TotalRefunded,
            TotalTransactions = result.TotalTransactions
        };

        if (result.AvailableYears != null)
        {
            response.AvailableYears.AddRange(result.AvailableYears);
        }

        if (result.AvailableMonths != null)
        {
            response.AvailableMonths.AddRange(result.AvailableMonths);
        }

        foreach (var item in result.ByMethod)
        {
            response.ByMethod.Add(new PaymentMethodBreakdownItem
            {
                Method = item.Method,
                Amount = item.Amount,
                Count = item.Count
            });
        }

        foreach (var p in result.Payments)
        {
            response.Payments.Add(MapLotPaymentItem(p));
        }

        if (result.DailyBreakdown != null)
        {
            foreach (var d in result.DailyBreakdown)
            {
                response.DailyBreakdown.Add(new SmartParking.Shared.Grpc.Payment.DailyRevenueItem
                {
                    Date = d.Date,
                    NetRevenue = d.NetRevenue,
                    RefundedAmount = d.RefundedAmount,
                    TransactionCount = d.TransactionCount
                });
            }
        }

        if (result.ByPaymentType != null)
        {
            foreach (var t in result.ByPaymentType)
            {
                response.ByPaymentType.Add(new PaymentTypeBreakdownItem
                {
                    PaymentType = t.PaymentType,
                    Amount = t.Amount,
                    Count = t.Count
                });
            }
        }

        return response;
    }

    /// <summary>
    /// Computes period-scoped lot revenue breakdowns and full transaction ledger for dashboard Excel export.
    /// </summary>
    /// <param name="request">Lot revenue report request containing lot ID and optional UTC bounds.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>Period-scoped <see cref="GetLotRevenueReportResponse"/>.</returns>
    public override async Task<GetLotRevenueReportResponse> GetLotRevenueReport(
        GetLotRevenueReportRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "ParkingLotId must be a valid GUID."));
        }

        var result = await _sender.Send(
            new GetLotRevenueReportQuery(
                lotId,
                ParseOptionalUtc(request.FromUtc),
                ParseOptionalUtc(request.ToUtc),
                request.ReferenceIds.Count > 0 ? request.ReferenceIds.ToList() : null),
            context.CancellationToken);

        var response = new GetLotRevenueReportResponse
        {
            GrossRevenue = result.GrossRevenue,
            TotalRefunded = result.TotalRefunded,
            NetRevenue = result.NetRevenue,
            TotalTransactions = result.TotalTransactions
        };

        response.AvailableYears.AddRange(result.AvailableYears);
        if (result.AvailableMonths != null)
        {
            response.AvailableMonths.AddRange(result.AvailableMonths);
        }

        foreach (var item in result.ByMethod)
        {
            response.ByMethod.Add(new ReportMethodBreakdownItem
            {
                Method = item.Method,
                GrossAmount = item.GrossAmount,
                RefundedAmount = item.RefundedAmount,
                NetAmount = item.NetAmount,
                Count = item.Count
            });
        }

        foreach (var item in result.ByTransactionType)
        {
            response.ByTransactionType.Add(new ReportTransactionTypeBreakdownItem
            {
                TransactionType = item.TransactionType,
                GrossAmount = item.GrossAmount,
                RefundedAmount = item.RefundedAmount,
                NetAmount = item.NetAmount,
                Count = item.Count
            });
        }

        foreach (var p in result.Payments)
        {
            response.Payments.Add(MapLotPaymentItem(p));
        }

        return response;
    }

    /// <summary>
    /// Idempotently settles a session fee by wallet or records cash when a parking check-out finishes with a fee above zero.
    /// </summary>
    /// <param name="request">Session payment payload containing session ID, lot ID, fee, and optional metadata.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>The persisted or existing payment identifier and deduplication status.</returns>
    public override async Task<RecordSessionCashPaymentResponse> RecordSessionCashPayment(
        RecordSessionCashPaymentRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.SessionId, out var sessionId) || sessionId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "SessionId must be a valid GUID."));
        }

        if (!Guid.TryParse(request.ParkingLotId, out var lotId) || lotId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "ParkingLotId must be a valid GUID."));
        }

        Guid? staffUserId = Guid.TryParse(request.StaffUserId, out var parsedStaff) && parsedStaff != Guid.Empty
            ? parsedStaff
            : null;
        Guid? ownerUserId = Guid.TryParse(request.OwnerUserId, out var parsedOwner) && parsedOwner != Guid.Empty
            ? parsedOwner
            : null;
        DateTime? paidAtUtc = ParseOptionalUtc(request.PaidAtUtc);

        var result = await _sender.Send(
            new RecordInternalSessionCashPaymentCommand(
                sessionId,
                lotId,
                request.Amount,
                staffUserId,
                ownerUserId,
                string.IsNullOrWhiteSpace(request.LicensePlate) ? null : request.LicensePlate.Trim(),
                paidAtUtc,
                request.TryWallet),
            context.CancellationToken);

        return new RecordSessionCashPaymentResponse
        {
            PaymentId = result.PaymentId.ToString(),
            TransactionReference = result.TransactionReference,
            AlreadyRecorded = result.AlreadyRecorded,
            PaidWithWallet = result.PaidWithWallet
        };
    }

    /// <summary>Checks the estimated Auto-pay fee without creating a payment.</summary>
    /// <param name="request">Owner identifier and estimated exit fee.</param>
    /// <param name="context">The gRPC call context.</param>
    /// <returns>Whether the wallet is currently eligible.</returns>
    public override async Task<CanAutoPaySessionFeeResponse> CanAutoPaySessionFee(
        CanAutoPaySessionFeeRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.OwnerUserId, out var ownerId) || ownerId == Guid.Empty)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid wallet owner."));

        var eligible = await _sender.Send(new CanAutoPaySessionFeeQuery(ownerId, request.AmountVnd), context.CancellationToken);
        return new CanAutoPaySessionFeeResponse { Eligible = eligible };
    }

    /// <summary>Verifies an owner's PIN and eligibility when enabling automatic vehicle payments.</summary>
    /// <param name="request">The owner and wallet PIN verified for Vehicle Service.</param>
    /// <param name="context">gRPC call context.</param>
    /// <returns>An empty error on successful authorization.</returns>
    public override async Task<AuthorizeVehicleAutoPaymentResponse> AuthorizeVehicleAutoPayment(
        AuthorizeVehicleAutoPaymentRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId) || userId == Guid.Empty)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid wallet owner."));

        var error = await _sender.Send(
            new AuthorizeVehicleAutoPaymentCommand(userId, request.Pin), context.CancellationToken);
        return new AuthorizeVehicleAutoPaymentResponse { Error = error };
    }

    /// <summary>
    /// Validates a user's loyalty voucher against a booking subtotal so Booking Service can lock the discounted total securely.
    /// </summary>
    /// <param name="request">Validation request containing user ID, voucher code, and subtotal.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>Validation result and discount amount in VND.</returns>
    public override async Task<ValidateLoyaltyVoucherResponse> ValidateLoyaltyVoucher(
        ValidateLoyaltyVoucherRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId) || string.IsNullOrWhiteSpace(request.VoucherCode))
        {
            return new ValidateLoyaltyVoucherResponse
            {
                Valid = false,
                DiscountAmount = 0,
                Message = "Thông tin voucher không hợp lệ."
            };
        }

        var result = await _sender.Send(
            new ValidateLoyaltyVoucherQuery(userId, request.VoucherCode, request.OrderAmountVnd),
            context.CancellationToken);

        return new ValidateLoyaltyVoucherResponse
        {
            Valid = result.Valid,
            DiscountAmount = result.DiscountAmount,
            Message = result.Message
        };
    }

    /// <summary>
    /// Parses an optional ISO-8601 timestamp string into a UTC <see cref="DateTime"/>.
    /// </summary>
    /// <param name="raw">Raw timestamp string from gRPC request.</param>
    /// <returns>Parsed UTC <see cref="DateTime"/>, or <c>null</c> when empty or invalid.</returns>
    private static DateTime? ParseOptionalUtc(string? raw) =>
        DateTime.TryParse(
            raw,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
            out var parsed)
            ? parsed
            : null;

    /// <summary>
    /// Maps a <see cref="LotPaymentRecord"/> domain/application projection into a gRPC <see cref="LotPaymentItem"/>.
    /// </summary>
    /// <param name="p">Lot payment record.</param>
    /// <returns>Mapped protobuf payment item.</returns>
    private static LotPaymentItem MapLotPaymentItem(LotPaymentRecord p) =>
        new()
        {
            Id = p.Id.ToString(),
            TransactionReference = p.TransactionReference,
            Amount = p.Amount,
            RefundedAmount = p.RefundedAmount,
            PaymentMethod = p.PaymentMethod,
            PaymentType = p.PaymentType,
            OrderReferenceId = p.OrderReferenceId,
            PaidAtUtc = p.PaidAtUtc.ToString("O"),
            OrderInfo = p.OrderInfo,
            VehiclePlate = p.VehiclePlate,
            VehicleType = p.VehicleType,
            TransactionType = p.TransactionType
        };
}
