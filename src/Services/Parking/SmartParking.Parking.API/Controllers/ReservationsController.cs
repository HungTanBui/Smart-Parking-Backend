using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Parking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetActiveReservationByUser;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Controller for managing parking spot reservations and the 15-minute pending hold lifecycle (US-4.1, US-4.3).
/// </summary>
[Route("api/v1/reservations")]
[Authorize]
public class ReservationsController : ApiControllerBase
{
    private readonly ISender _sender;
    private readonly IParkingSlotRepository _slotRepository;
    private readonly IHubContext<ParkingHub, IParkingHubClient> _hubContext;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReservationsController"/> class.
    /// </summary>
    /// <param name="sender">The MediatR sender instance.</param>
    /// <param name="slotRepository">The parking slot repository.</param>
    /// <param name="hubContext">The SignalR parking hub context.</param>
    public ReservationsController(
        ISender sender,
        IParkingSlotRepository slotRepository,
        IHubContext<ParkingHub, IParkingHubClient> hubContext) : base(sender)
    {
        _sender = sender;
        _slotRepository = slotRepository;
        _hubContext = hubContext;
    }

    /// <summary>
    /// Creates a 15-minute pending reservation for a parking slot and starts the countdown.
    /// </summary>
    /// <param name="request">The reservation creation request details.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A 201 Created response containing the created reservation and remaining hold seconds.</returns>
    [HttpPost("pending")]
    [ProducesResponseType(typeof(ApiResponse<ReservationDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> CreatePendingReservation(
        [FromBody] CreateReservationRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();

        var command = new CreatePendingReservationCommand(
            UserId: userId,
            ParkingLotId: request.ParkingLotId,
            SlotId: request.SlotId,
            PlateNumber: request.PlateNumber,
            VehicleType: request.VehicleType,
            StartTime: request.StartTime,
            EndTime: request.EndTime);

        var result = await _sender.Send(command, cancellationToken);

        // Broadcast real-time SignalR event to update the 2D/3D map
        var slot = await _slotRepository.GetByIdAsync(result.SlotId, cancellationToken);
        if (slot != null)
        {
            var slotDto = ParkingSlotDto.From(slot);
            await _hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slotDto);
            await _hubContext.Clients.All.SlotStatusChanged(slotDto);
        }

        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<ReservationDto>.Ok(result, ErrorCodes.MSG_RESERVATION_PENDING_CREATED));
    }

    /// <summary>
    /// Retrieves the details and live countdown of a specific reservation by its unique identifier.
    /// </summary>
    /// <param name="id">The GUID identifier of the reservation.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The reservation details with remaining countdown seconds.</returns>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ReservationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetReservationById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var isStaffOrAdmin = User.IsInRole("Staff") || User.IsInRole("Manager") || IsAdmin();

        var query = new GetReservationByIdQuery(id, userId, isStaffOrAdmin);
        var result = await _sender.Send(query, cancellationToken);

        return Ok(ApiResponse<ReservationDto>.Ok(result));
    }

    /// <summary>
    /// Lists slots of a lot that can be reserved for the window [startTime, endTime) (UTC).
    /// </summary>
    /// <param name="lotId">The parking lot identifier.</param>
    /// <param name="startTime">Window start (UTC, ISO 8601).</param>
    /// <param name="endTime">Window end (UTC, ISO 8601).</param>
    /// <param name="floor">Optional floor number filter.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Bookable slots ordered by floor and slot code.</returns>
    [HttpGet("availability")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ParkingSlotDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetAvailability(
        [FromQuery] Guid lotId,
        [FromQuery] DateTime startTime,
        [FromQuery] DateTime endTime,
        [FromQuery] int? floor,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetSlotAvailabilityQuery(lotId, startTime.ToUniversalTime(), endTime.ToUniversalTime(), floor), cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<ParkingSlotDto>>.Ok(result));
    }

    /// <summary>
    /// Retrieves the active or pending reservation for the currently authenticated user.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active reservation details or null if no active reservation exists.</returns>
    [HttpGet("active")]
    [ProducesResponseType(typeof(ApiResponse<ReservationDto?>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetActiveReservation(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var query = new GetActiveReservationByUserQuery(userId);
        var result = await _sender.Send(query, cancellationToken);

        return Ok(ApiResponse<ReservationDto?>.Ok(result));
    }

    /// <summary>
    /// Cancels a booking proactively with refund rules (US-4.3).
    /// URL: POST /api/v1/bookings/{booking_id}/cancel
    /// If cancelled > 1 hour before start time: 100% refund.
    /// If cancelled <= 1 hour before start time: 0% refund.
    /// If cancelled in Pending state: no refund (not yet paid).
    /// </summary>
    /// <param name="bookingId">The booking identifier (GUID or ReservationCode like BK-992811 / RES-...).</param>
    /// <param name="request">Optional request body containing cancellation reason.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>API response containing cancellation status, refund details and timestamps.</returns>
    [HttpPost("/api/v1/bookings/{bookingId}/cancel")]
    [HttpPost("{bookingId}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<CancelReservationResponseData>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CancelBooking(
        string bookingId,
        [FromBody] CancelReservationRequest? request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var isStaffOrAdmin = User.IsInRole("Staff") || User.IsInRole("Manager") || IsAdmin();

        var command = new CancelReservationCommand(
            bookingId: bookingId,
            userId: userId,
            reason: request?.Reason,
            isStaffOrAdmin: isStaffOrAdmin);

        var result = await _sender.Send(command, cancellationToken);

        // Broadcast real-time SignalR event to reflect available slot on maps
        var slot = await _slotRepository.GetByIdAsync(result.SlotId, cancellationToken);
        if (slot != null)
        {
            var slotDto = ParkingSlotDto.From(slot);
            await _hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slotDto);
            await _hubContext.Clients.All.SlotStatusChanged(slotDto);
        }

        return Ok(ApiResponse<CancelReservationResponseData>.Ok(result.Data, result.Message));
    }

    /// <summary>
    /// Cancels a reservation before payment or expiration (backward compatibility PATCH endpoint).
    /// </summary>
    /// <param name="id">The GUID identifier of the reservation to cancel.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The updated reservation details showing Cancelled status.</returns>
    [HttpPatch("{id:guid}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<ReservationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CancelReservation(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var isStaffOrAdmin = User.IsInRole("Staff") || User.IsInRole("Manager") || IsAdmin();

        var command = new CancelReservationCommand(
            reservationId: id,
            userId: userId,
            isStaffOrAdmin: isStaffOrAdmin);

        var result = await _sender.Send(command, cancellationToken);

        // Broadcast real-time SignalR event to reflect available slot on maps
        var slot = await _slotRepository.GetByIdAsync(result.SlotId, cancellationToken);
        if (slot != null)
        {
            var slotDto = ParkingSlotDto.From(slot);
            await _hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slotDto);
            await _hubContext.Clients.All.SlotStatusChanged(slotDto);
        }

        return Ok(ApiResponse<ReservationDto>.Ok(result.Reservation, result.Message));
    }
}
