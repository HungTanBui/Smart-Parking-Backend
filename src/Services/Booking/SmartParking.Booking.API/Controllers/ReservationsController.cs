using SmartParking.Booking.Application.Features.Reservations.Queries.LookupReservations;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Booking.API.Controllers.Base;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetActiveReservationByUser;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationQuote;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Booking.API.Controllers;

/// <summary>
/// Controller for managing parking spot reservations and the 15-minute pending hold lifecycle.
/// </summary>
[Route("api/v1/reservations")]
[Authorize]
public class ReservationsController : ApiControllerBase
{
    private readonly ISender _sender;

    /// <summary>
    /// Initializes a new instance of <see cref="ReservationsController"/>.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    public ReservationsController(ISender sender) : base(sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Creates a 15-minute pending reservation for a parking slot.
    /// </summary>
    /// <param name="request">Reservation details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created reservation DTO.</returns>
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

        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<ReservationDto>.Ok(result, ErrorCodes.MSG_RESERVATION_PENDING_CREATED));
    }

    /// <summary>
    /// Retrieves a specific reservation by ID.
    /// </summary>
    /// <param name="id">Reservation ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Reservation details; 404 unless the caller owns it, works at its lot (staff on duty / lot manager)
    /// or is an admin.</returns>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ReservationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetReservationById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var query = new GetReservationByIdQuery(id, GetLotCaller());
        var result = await _sender.Send(query, cancellationToken);

        return Ok(ApiResponse<ReservationDto>.Ok(result));
    }

    /// <summary>
    /// Lists slots of a lot that can be reserved for the given time window [startTime, endTime) (UTC).
    /// </summary>
    /// <param name="lotId">Parking lot ID.</param>
    /// <param name="startTime">Start time (UTC).</param>
    /// <param name="endTime">End time (UTC).</param>
    /// <param name="floor">Optional floor filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Bookable slots.</returns>
    [HttpGet("availability")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<BookableSlotDto>>), StatusCodes.Status200OK)]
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

        return Ok(ApiResponse<IReadOnlyList<BookableSlotDto>>.Ok(result));
    }

    /// <summary>
    /// Calculates price quote before booking (Bug H8).
    /// </summary>
    /// <param name="lotId">Parking lot ID.</param>
    /// <param name="startTime">Start time (UTC).</param>
    /// <param name="endTime">End time (UTC).</param>
    /// <param name="bookingType">Hourly or Monthly.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Price quote DTO.</returns>
    [HttpGet("quote")]
    [ProducesResponseType(typeof(ApiResponse<ReservationQuoteDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetQuote(
        [FromQuery] Guid lotId,
        [FromQuery] DateTime startTime,
        [FromQuery] DateTime endTime,
        [FromQuery] string? bookingType,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetReservationQuoteQuery(lotId, startTime.ToUniversalTime(), endTime.ToUniversalTime(), bookingType),
            cancellationToken);

        return Ok(ApiResponse<ReservationQuoteDto>.Ok(result));
    }

    /// <summary>
    /// Retrieves active or pending reservation for current user.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Active reservation DTO or null.</returns>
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
    /// Booking history of the current user.
    /// </summary>
    /// <param name="page">Page number.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="search">Optional keyword search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated reservation history.</returns>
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
    /// Cancels a pending reservation before payment or expiration.
    /// </summary>
    /// <param name="id">Reservation ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Cancelled reservation DTO; 404 unless the caller owns it, manages its lot or is an admin.</returns>
    [HttpPatch("{id:guid}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<ReservationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CancelReservation(
        Guid id,
        CancellationToken cancellationToken)
    {
        var command = new CancelReservationCommand(id, GetLotCaller());
        var result = await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse<ReservationDto>.Ok(result, ErrorCodes.MSG_RESERVATION_CANCELLED));
    }

    /// <summary>
    /// Confirms pending reservation after checking with Payment Service that it was paid in full.
    /// </summary>
    /// <param name="id">Reservation ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Confirmed reservation DTO.</returns>
    [HttpPost("{id:guid}/confirm-payment")]
    [ProducesResponseType(typeof(ApiResponse<ReservationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ConfirmPayment(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ConfirmReservationPaymentCommand(id, GetUserId()), cancellationToken);
        return Ok(ApiResponse<ReservationDto>.Ok(result));
    }

    /// <summary>
    /// Staff ticket lookup at a lot by reservation code or plate (GAP-LOOKUP). Code wins when both are given.
    /// </summary>
    /// <param name="lotId">Lot the caller works at.</param>
    /// <param name="code">Reservation code from the driver's ticket.</param>
    /// <param name="plate">Vehicle plate, separators optional.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching Pending/Confirmed reservations that have not ended; 403 when the caller is not on duty at the lot.</returns>
    [HttpGet("lookup")]
    [Authorize(Roles = "Staff,Manager,Admin")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ReservationDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> LookupReservations(
        [FromQuery] Guid lotId,
        [FromQuery] string? code,
        [FromQuery] string? plate,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new LookupReservationsQuery(lotId, code, plate, GetLotCaller()), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ReservationDto>>.Ok(result));
    }

    /// <summary>The signed-in caller with the roles the per-lot checks need.</summary>
    private LotCaller GetLotCaller() =>
        new(GetUserId(), IsAdmin(), User.IsInRole("Manager"), User.IsInRole("Staff"));
}
