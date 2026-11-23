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

    public BookingServiceGateway(
        BookingGrpc.BookingGrpcClient bookingClient,
        ILogger<BookingServiceGateway> logger)
    {
        _bookingClient = bookingClient;
        _logger = logger;
    }

    /// <inheritdoc/>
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
                CancellationRefundPercent: response.HasCancellationRefundPercent ? response.CancellationRefundPercent : null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gọi Booking Service gRPC GetBookingById cho {BookingId}.", bookingId);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> ConfirmBookingAsync(Guid bookingId, Guid paymentTransactionId, long amount, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _bookingClient.ConfirmBookingAsync(
                new ConfirmBookingRequest
                {
                    ReservationId = bookingId.ToString(),
                    PaymentTransactionId = paymentTransactionId.ToString(),
                    Amount = amount,
                    PaymentType = "BookingDeposit"
                },
                cancellationToken: cancellationToken);

            return response.Success;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gọi Booking Service gRPC ConfirmBooking cho {BookingId}.", bookingId);
            return false;
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetLotOrderReferencesAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _bookingClient.GetLotOrderReferencesAsync(
                new GetLotOrderReferencesRequest { ParkingLotId = parkingLotId.ToString() },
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

