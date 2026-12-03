using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Gateway client kết nối với Booking Service qua gRPC để tra cứu và xác nhận đặt chỗ.
/// </summary>
public class BookingServiceGateway : IBookingServiceGateway
{
    private readonly BookingGrpc.BookingGrpcClient _bookingClient;
    private readonly ILogger<BookingServiceGateway> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="BookingServiceGateway"/>.
    /// </summary>
    /// <param name="bookingClient">Generated Booking gRPC client.</param>
    /// <param name="logger">Logger.</param>
    public BookingServiceGateway(
        BookingGrpc.BookingGrpcClient bookingClient,
        ILogger<BookingServiceGateway> logger)
    {
        _bookingClient = bookingClient;
        _logger = logger;
    }

    /// <summary>
    /// Fetches booking or subscription order details from Booking Service via gRPC.
    /// </summary>
    /// <param name="bookingId">Reservation or subscription order identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Booking details if found; otherwise <c>null</c>.</returns>
    public async Task<BookingDetails?> GetBookingDetailsAsync(Guid bookingId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _bookingClient.GetBookingByIdAsync(
                new GetBookingRequest { ReservationId = bookingId.ToString() },
                cancellationToken: cancellationToken);

            if (!response.Exists)
            {
                return null;
            }

            Guid? confirmedTxId = Guid.TryParse(response.ConfirmedPaymentTransactionId, out var parsedConfirmedId)
                ? parsedConfirmedId
                : null;
            var orderKind = string.IsNullOrWhiteSpace(response.OrderKind) ? "Reservation" : response.OrderKind;

            List<Guid>? extensionIds = null;
            if (response.ExtensionIds is { Count: > 0 })
            {
                extensionIds = new List<Guid>(response.ExtensionIds.Count);
                foreach (var rawExtensionId in response.ExtensionIds)
                {
                    if (Guid.TryParse(rawExtensionId, out var parsedExtensionId))
                    {
                        extensionIds.Add(parsedExtensionId);
                    }
                }
            }

            return new BookingDetails(
                Id: Guid.Parse(response.ReservationId),
                Code: response.ReservationCode,
                UserId: Guid.TryParse(response.UserId, out var uGuid) ? uGuid : Guid.Empty,
                ParkingLotId: Guid.TryParse(response.ParkingLotId, out var pGuid) ? pGuid : Guid.Empty,
                SlotId: Guid.TryParse(response.SlotId, out var sGuid) ? sGuid : Guid.Empty,
                SlotCode: response.SlotCode,
                PlateNumber: response.PlateNumber,
                Status: response.Status,
                TotalAmount: response.TotalAmount,
                IsHoldExpired: response.IsHoldExpired,
                HoldExpiresAt: DateTime.TryParse(response.HoldExpiresAt, out var expires) ? expires : DateTime.MinValue,
                CancelledAt: DateTime.TryParse(response.CancelledAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out var cancelled) ? cancelled : null,
                CancellationRefundPercent: response.HasCancellationRefundPercent ? response.CancellationRefundPercent : null,
                OrderKind: orderKind,
                ConfirmedPaymentTransactionId: confirmedTxId,
                IsExtensionOrder: response.IsExtensionOrder,
                ExtensionAmount: response.ExtensionAmount,
                ExtensionIds: extensionIds);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gọi Booking Service gRPC GetBookingById cho {BookingId}.", bookingId);
            return null;
        }
    }

    /// <summary>
    /// Confirms a booking or subscription order with Booking Service over gRPC.
    /// </summary>
    /// <param name="bookingId">Booking or subscription order identifier.</param>
    /// <param name="paymentTransactionId">Payment transaction identifier.</param>
    /// <param name="amount">Paid amount in VND.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if confirmed; otherwise <c>false</c>.</returns>
    public async Task<bool> ConfirmBookingAsync(Guid bookingId, Guid paymentTransactionId, long amount, CancellationToken cancellationToken = default)
    {
        var result = await ConfirmBookingWithOutcomeAsync(
            bookingId,
            paymentTransactionId,
            amount,
            "BookingDeposit",
            cancellationToken);

        return result.Status == BookingConfirmationStatus.Confirmed;
    }

    /// <summary>
    /// Calls Booking gRPC ConfirmBooking and classifies the result into Confirmed, Rejected, or Uncertain
    /// so transport timeouts do not prematurely trigger refunds.
    /// </summary>
    /// <param name="bookingId">Booking or subscription order identifier.</param>
    /// <param name="paymentTransactionId">Payment transaction identifier.</param>
    /// <param name="amount">Paid amount in VND.</param>
    /// <param name="paymentType">Payment type (<c>BookingDeposit</c> or <c>MonthlySubscription</c>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Classified confirmation outcome.</returns>
    public async Task<BookingConfirmationResult> ConfirmBookingWithOutcomeAsync(
        Guid bookingId,
        Guid paymentTransactionId,
        long amount,
        string paymentType = "BookingDeposit",
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _bookingClient.ConfirmBookingAsync(
                new ConfirmBookingRequest
                {
                    ReservationId = bookingId.ToString(),
                    PaymentTransactionId = paymentTransactionId.ToString(),
                    Amount = amount,
                    PaymentType = string.IsNullOrWhiteSpace(paymentType) ? "BookingDeposit" : paymentType
                },
                cancellationToken: cancellationToken);

            return response.Success
                ? new BookingConfirmationResult(BookingConfirmationStatus.Confirmed, response.Message)
                : new BookingConfirmationResult(BookingConfirmationStatus.Rejected, response.Message);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.InvalidArgument or StatusCode.FailedPrecondition or StatusCode.NotFound)
        {
            _logger.LogWarning(ex, "Booking Service gRPC từ chối xác nhận {BookingId} ({StatusCode}).", bookingId, ex.StatusCode);
            return new BookingConfirmationResult(BookingConfirmationStatus.Rejected, ex.Status.Detail);
        }
        catch (RpcException ex)
        {
            _logger.LogError(ex, "Lỗi transport gRPC ({StatusCode}) khi xác nhận đặt chỗ {BookingId}.", ex.StatusCode, bookingId);
            return new BookingConfirmationResult(BookingConfirmationStatus.Uncertain, ex.Status.Detail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi không xác định khi gọi Booking Service gRPC ConfirmBooking cho {BookingId}.", bookingId);
            return new BookingConfirmationResult(BookingConfirmationStatus.Uncertain, ex.Message);
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetLotOrderReferencesAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _bookingClient.GetLotOrderReferencesAsync(
                new GetLotOrderReferencesRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.Add(TimeSpan.FromSeconds(8)),
                cancellationToken: cancellationToken);

            return response.ReferenceIds.ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Lỗi khi gọi Booking Service gRPC GetLotOrderReferences cho {ParkingLotId}.", parkingLotId);
            return Array.Empty<string>();
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BookingOrderReferenceMetadata>> GetLotOrderReferenceDetailsAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _bookingClient.GetLotOrderReferencesAsync(
                new GetLotOrderReferencesRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.Add(TimeSpan.FromSeconds(8)),
                cancellationToken: cancellationToken);

            if (response.Items.Count > 0)
            {
                return response.Items
                    .Select(i => new BookingOrderReferenceMetadata(
                        i.ReferenceId,
                        i.PlateNumber,
                        i.VehicleType,
                        i.TransactionType))
                    .ToList();
            }

            return response.ReferenceIds
                .Select(id => new BookingOrderReferenceMetadata(id, string.Empty, string.Empty, string.Empty))
                .ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Lỗi khi gọi Booking Service gRPC GetLotOrderReferences chi tiết cho {ParkingLotId}.", parkingLotId);
            return Array.Empty<BookingOrderReferenceMetadata>();
        }
    }
}

