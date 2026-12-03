using FluentValidation;
using SmartParking.Booking.Application.Features.Reservations.Queries.LookupReservations;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Booking.API.Controllers.Base;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Common.Time;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationExtensionPayment;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.ExtendReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetActiveReservationByUser;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationExtensionQuote;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationQuote;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetSlotSchedules;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetStaffReservations;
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
            StartTime: ReservationTime.ToUtc(request.StartTime),
            EndTime: ReservationTime.ToUtc(request.EndTime),
            BookingType: request.BookingType,
            VoucherCode: request.VoucherCode,
            PaymentMethod: request.PaymentMethod);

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
    /// Returns a slim, unwrapped JSON array containing only valuable slot availability metadata.
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="startTime">Requested window start time (UTC).</param>
    /// <param name="endTime">Requested window end time (UTC).</param>
    /// <param name="floor">Optional zero-based floor filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Unwrapped array of <see cref="BookableSlotDto"/> or a simple validation message on 400 Bad Request.</returns>
    [HttpGet("availability")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<BookableSlotDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetAvailability(
        [FromQuery] Guid lotId,
        [FromQuery] DateTime startTime,
        [FromQuery] DateTime endTime,
        [FromQuery] int? floor,
        CancellationToken cancellationToken)
    {
        if (lotId == Guid.Empty)
        {
            return BadRequest(new { message = "ID bãi đỗ xe không được để trống." });
        }

        var startUtc = startTime.ToUniversalTime();
        var endUtc = endTime.ToUniversalTime();
        if (endUtc <= startUtc)
        {
            return BadRequest(new { message = "Thời gian kết thúc phải lớn hơn thời gian bắt đầu." });
        }

        try
        {
            var result = await _sender.Send(
                new GetSlotAvailabilityQuery(lotId, startUtc, endUtc, floor), cancellationToken);

            // Return direct unwrapped JSON array without envelope overhead
            return Ok(result);
        }
        catch (ValidationException ex)
        {
            var message = ex.Errors.FirstOrDefault()?.ErrorMessage ?? ErrorCodes.MSG_VALIDATION_FAILED;
            return BadRequest(new { message });
        }
    }

    /// <summary>
    /// Lists active booked time intervals for parking slots within [from, to) (UTC).
    /// Accessible publicly so drivers browsing the map can inspect when slots are reserved.
    /// Returns a slim, unwrapped JSON array containing only slotCode, startTime, and endTime.
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="from">Query window start time (UTC).</param>
    /// <param name="to">Query window end time (UTC).</param>
    /// <param name="slotCode">Optional slot code filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Unwrapped array of <see cref="SlotBookedIntervalDto"/> or a simple validation message on 400 Bad Request.</returns>
    [HttpGet("schedules")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<SlotBookedIntervalDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSlotSchedules(
        [FromQuery] Guid lotId,
        [FromQuery] DateTime from,
        [FromQuery] DateTime to,
        [FromQuery] string? slotCode,
        CancellationToken cancellationToken)
    {
        if (lotId == Guid.Empty)
        {
            return BadRequest(new { message = "ID bãi đỗ xe không được để trống." });
        }

        var fromUtc = from.ToUniversalTime();
        var toUtc = to.ToUniversalTime();
        if (toUtc <= fromUtc)
        {
            return BadRequest(new { message = "Thời gian kết thúc phải lớn hơn thời gian bắt đầu." });
        }

        if ((toUtc - fromUtc).TotalDays > 31)
        {
            return BadRequest(new { message = "Khoảng thời gian tra cứu lịch đặt chỗ tối đa là 31 ngày." });
        }

        try
        {
            var result = await _sender.Send(
                new GetSlotSchedulesQuery(lotId, fromUtc, toUtc, slotCode), cancellationToken);

            // Return direct unwrapped JSON array without envelope overhead
            return Ok(result);
        }
        catch (ValidationException ex)
        {
            var message = ex.Errors.FirstOrDefault()?.ErrorMessage ?? ErrorCodes.MSG_VALIDATION_FAILED;
            return BadRequest(new { message });
        }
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
            new GetReservationQuoteQuery(lotId, ReservationTime.ToUtc(startTime), ReservationTime.ToUtc(endTime), bookingType),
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
    /// <param name="status">Optional lifecycle status filter (<c>pending_payment</c>, <c>confirmed</c>, <c>active</c>, <c>expired</c>, <c>cancelled</c>, or <c>all</c>).</param>
    /// <param name="search">Optional keyword search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated reservation history.</returns>
    [HttpGet("mine")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ReservationDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyReservations(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new GetMyReservationsQuery(GetUserId(), page, pageSize, status, search), cancellationToken);
        return Ok(ApiResponse<PagedResult<ReservationDto>>.Ok(result));
    }

    /// <summary>
    /// Aggregated reservation counts across the 5 lifecycle states for the current user's history dashboard.
    /// </summary>
    /// <param name="search">Optional keyword filter matching <c>GET /api/v1/reservations/mine</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated counts per lifecycle status.</returns>
    [HttpGet("mine/summary")]
    [ProducesResponseType(typeof(ApiResponse<ReservationHistorySummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyReservationsSummary(
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new GetMyReservationsSummaryQuery(GetUserId(), search), cancellationToken);
        return Ok(ApiResponse<ReservationHistorySummaryDto>.Ok(result));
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
    /// Calculates price quote and slot availability for extending an hourly reservation.
    /// </summary>
    /// <param name="id">Reservation identifier.</param>
    /// <param name="newEndTime">Requested new end time (UTC or offset-aware ISO-8601).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Extension quote DTO.</returns>
    [HttpGet("{id:guid}/extend-quote")]
    [ProducesResponseType(typeof(ApiResponse<ReservationExtensionQuoteDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetExtendQuote(
        Guid id,
        [FromQuery] DateTime newEndTime,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetReservationExtensionQuoteQuery(id, GetUserId(), ReservationTime.ToUtc(newEndTime)),
            cancellationToken);
        return Ok(ApiResponse<ReservationExtensionQuoteDto>.Ok(result));
    }

    /// <summary>
    /// Extends an active hourly reservation's end time immediately, choosing either immediate payment or pay-at-exit.
    /// </summary>
    /// <param name="id">Reservation identifier.</param>
    /// <param name="request">Extension request payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created extension DTO.</returns>
    [HttpPost("{id:guid}/extend")]
    [ProducesResponseType(typeof(ApiResponse<ReservationExtensionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ExtendReservation(
        Guid id,
        [FromBody] ExtendReservationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new ExtendReservationCommand(id, GetUserId(), ReservationTime.ToUtc(request.NewEndTime), request.PayNow),
            cancellationToken);
        return Ok(ApiResponse<ReservationExtensionDto>.Ok(result, ErrorCodes.MSG_EXTENSION_CREATED));
    }

    /// <summary>
    /// Confirms payment for an awaiting-payment reservation extension after verifying Payment Service evidence.
    /// </summary>
    /// <param name="id">Reservation identifier.</param>
    /// <param name="extensionId">Extension identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Confirmed extension DTO.</returns>
    [HttpPost("{id:guid}/extensions/{extensionId:guid}/confirm-payment")]
    [ProducesResponseType(typeof(ApiResponse<ReservationExtensionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ConfirmExtensionPayment(
        Guid id,
        Guid extensionId,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new ConfirmReservationExtensionPaymentCommand(id, extensionId, GetUserId()),
            cancellationToken);
        return Ok(ApiResponse<ReservationExtensionDto>.Ok(result, ErrorCodes.MSG_EXTENSION_PAYMENT_CONFIRMED));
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

    /// <summary>Returns the reservation roster for a lot where the staff member is on duty.</summary>
    /// <param name="lotId">The selected duty lot.</param>
    /// <param name="search">An optional booking code, plate, or slot fragment.</param>
    /// <param name="page">The one-based page number.</param>
    /// <param name="pageSize">The requested page size, capped at 50.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of reservations or a forbidden response for a different lot.</returns>
    [HttpGet("staff")]
    [Authorize(Roles = "Staff")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ReservationDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetStaffReservations(
        [FromQuery] Guid lotId,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new GetStaffReservationsQuery(lotId, GetLotCaller(), page, pageSize, search), cancellationToken);
        return Ok(ApiResponse<PagedResult<ReservationDto>>.Ok(result));
    }
}
