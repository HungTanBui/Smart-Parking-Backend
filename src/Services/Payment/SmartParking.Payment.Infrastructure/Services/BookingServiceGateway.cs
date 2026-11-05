using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Gateway client kết nối với Parking Service qua gRPC để tra cứu và xác nhận đặt chỗ.
/// </summary>
public class BookingServiceGateway : IBookingServiceGateway
{
    private readonly ParkingLotGrpc.ParkingLotGrpcClient _parkingClient;
    private readonly ILogger<BookingServiceGateway> _logger;

    public BookingServiceGateway(
        ParkingLotGrpc.ParkingLotGrpcClient parkingClient,
        ILogger<BookingServiceGateway> logger)
    {
        _parkingClient = parkingClient;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<BookingDetails?> GetBookingDetailsAsync(Guid bookingId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _parkingClient.GetReservationByIdAsync(
                new GetReservationRequest { ReservationId = bookingId.ToString() },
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
                HoldExpiresAt: DateTime.TryParse(response.HoldExpiresAt, out var expires) ? expires : DateTime.MinValue);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gọi Parking Service gRPC GetReservationById cho {BookingId}.", bookingId);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> ConfirmBookingAsync(Guid bookingId, Guid paymentTransactionId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _parkingClient.ConfirmReservationAsync(
                new ConfirmReservationRequest
                {
                    ReservationId = bookingId.ToString(),
                    PaymentTransactionId = paymentTransactionId.ToString()
                },
                cancellationToken: cancellationToken);

            return response.Success;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gọi Parking Service gRPC ConfirmReservation cho {BookingId}.", bookingId);
            return false;
        }
    }
}

