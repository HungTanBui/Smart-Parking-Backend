using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Parking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetActiveReservationByUser;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetMyReservations;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Controller for managing parking spot reservations and the 15-minute pending hold lifecycle (US-4.1).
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
            EndTime: request.EndTime,
            BookingType: request.BookingType);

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
    /// Confirms payment for a pending reservation and locks the parking spot until EndTime.
    /// </summary>
    /// <param name="id">The GUID identifier of the reservation to confirm.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The updated reservation details showing Confirmed status.</returns>
    [HttpPost("{id:guid}/confirm")]
    [ProducesResponseType(typeof(ApiResponse<ReservationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ConfirmReservation(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var isStaffOrAdmin = User.IsInRole("Staff") || User.IsInRole("Manager") || IsAdmin();

        var command = new ConfirmReservationCommand(id, userId, isStaffOrAdmin);
        var result = await _sender.Send(command, cancellationToken);

        // Broadcast real-time SignalR event to reflect confirmed reserved slot on maps
        var slot = await _slotRepository.GetByIdAsync(result.SlotId, cancellationToken);
        if (slot != null)
        {
            var slotDto = ParkingSlotDto.From(slot);
            await _hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slotDto);
            await _hubContext.Clients.All.SlotStatusChanged(slotDto);
        }

        return Ok(ApiResponse<ReservationDto>.Ok(result, ErrorCodes.MSG_RESERVATION_CONFIRMED));
    }

    /// <summary>
    /// Booking history of the current user, newest first. <paramref name="pageSize"/> is capped at 50.
    /// </summary>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Items per page (1–50).</param>
    /// <param name="status">Optional status filter (Pending, Confirmed, Cancelled, Expired, Completed); omit for all.</param>
    /// <param name="search">Optional text matched against reservation code, plate number and slot code.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>One page of the user's reservations.</returns>
    [HttpGet("mine")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ReservationDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyReservations(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] ReservationStatus? status = null,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new GetMyReservationsQuery(GetUserId(), page, pageSize, status, search), cancellationToken);
        return Ok(ApiResponse<PagedResult<ReservationDto>>.Ok(result));
    }

    /// <summary>
    /// Cancels a pending reservation before payment or expiration and frees the reserved parking spot.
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

        var command = new CancelReservationCommand(id, userId, isStaffOrAdmin);
        var result = await _sender.Send(command, cancellationToken);

        // Broadcast real-time SignalR event to reflect available slot on maps
        var slot = await _slotRepository.GetByIdAsync(result.SlotId, cancellationToken);
        if (slot != null)
        {
            var slotDto = ParkingSlotDto.From(slot);
            await _hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slotDto);
            await _hubContext.Clients.All.SlotStatusChanged(slotDto);
        }

        return Ok(ApiResponse<ReservationDto>.Ok(result, ErrorCodes.MSG_RESERVATION_CANCELLED));
    }

    /// <summary>
    /// Confirms the caller's pending reservation after Parking checks with Payment Service that it was paid in full.
    /// Call it after the VNPay/PayOS return page; calling it again after success returns the same confirmed reservation.
    /// </summary>
    /// <param name="id">The GUID identifier of the reservation (used as the payment's orderReferenceId).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The confirmed reservation.</returns>
    [HttpPost("{id:guid}/confirm-payment")]
    [ProducesResponseType(typeof(ApiResponse<ReservationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ConfirmPayment(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConfirmReservationPaymentCommand(id, GetUserId()), cancellationToken);

        // Broadcast real-time SignalR event to reflect confirmed reserved slot on maps
        var slot = await _slotRepository.GetByIdAsync(result.SlotId, cancellationToken);
        if (slot != null)
        {
            var slotDto = ParkingSlotDto.From(slot);
            await _hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slotDto);
            await _hubContext.Clients.All.SlotStatusChanged(slotDto);
        }

        return Ok(ApiResponse<ReservationDto>.Ok(result));
    }
}
