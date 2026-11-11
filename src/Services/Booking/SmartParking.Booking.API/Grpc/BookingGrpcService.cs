using Grpc.Core;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Booking.API.Grpc;

/// <summary>
/// Implements the BookingGrpc service contract for internal inter-service communication.
/// </summary>
public class BookingGrpcService : BookingGrpc.BookingGrpcBase
{
    private readonly IReservationRepository _reservationRepository;
    private readonly ISender _sender;
    private readonly ILogger<BookingGrpcService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="BookingGrpcService"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="logger">Logger.</param>
    public BookingGrpcService(
        IReservationRepository reservationRepository,
        ISender sender,
        ILogger<BookingGrpcService> logger)
    {
        _reservationRepository = reservationRepository;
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

        var entity = await _reservationRepository.GetByIdAsync(reservationId, context.CancellationToken);
        if (entity == null)
        {
            return new GetBookingResponse { Exists = false };
        }

        var now = DateTime.UtcNow;
        return new GetBookingResponse
        {
            Exists = true,
            ReservationId = entity.Id.ToString(),
            ReservationCode = entity.ReservationCode,
            UserId = entity.UserId.ToString(),
            ParkingLotId = entity.ParkingLotId.ToString(),
            SlotId = entity.SlotId.ToString(),
            SlotCode = entity.SlotCode,
            PlateNumber = entity.PlateNumber,
            Status = entity.Status.ToString(),
            TotalAmount = entity.TotalAmount,
            IsHoldExpired = entity.IsHoldExpired(now),
            HoldExpiresAt = entity.HoldExpiresAt.ToString("o"),
            StartTime = entity.StartTime.ToString("o"),
            EndTime = entity.EndTime.ToString("o")
        };
    }

    /// <summary>
    /// Confirms a reservation upon payment receipt via internal gRPC call from Payment Service.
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

        try
        {
            await _sender.Send(
                new ConfirmReservationCommand(reservationId, null, IsStaffOrAdmin: true),
                context.CancellationToken);

            return new ConfirmBookingResponse
            {
                Success = true,
                Message = "Xác nhận đặt chỗ thành công."
            };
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

        var booking = await _reservationRepository.GetActiveConfirmedForPlateAsync(
            request.PlateNumber,
            lotId,
            DateTime.UtcNow,
            context.CancellationToken);

        if (booking == null)
        {
            return new CheckActiveBookingResponse { HasActiveBooking = false };
        }

        return new CheckActiveBookingResponse
        {
            HasActiveBooking = true,
            ReservationId = booking.Id.ToString(),
            SlotId = booking.SlotId.ToString(),
            SlotCode = booking.SlotCode,
            UserId = booking.UserId.ToString(),
            StartTime = booking.StartTime.ToString("o"),
            EndTime = booking.EndTime.ToString("o")
        };
    }
}
