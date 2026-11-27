using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Booking.API.Controllers.Base;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CancelSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.RenewSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetMySubscriptions;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionById;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionQuote;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Booking.API.Controllers;

/// <summary>
/// Controller for registering, renewing, quoting, and managing monthly parking subscriptions (US-4.4).
/// </summary>
[Route("api/v1/subscriptions")]
[Authorize]
public class SubscriptionsController : ApiControllerBase
{
    private readonly ISender _sender;

    /// <summary>
    /// Initializes a new instance of <see cref="SubscriptionsController"/>.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    public SubscriptionsController(ISender sender) : base(sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Previews the fee and remaining random-plan quota for a monthly subscription.
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="planType">Slot allocation mode (defaults to and only supports "Random").</param>
    /// <param name="startDate">Proposed start date (UTC).</param>
    /// <param name="months">Number of months (1..12).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Quote details including total amount and remaining random quota.</returns>
    [HttpGet("quote")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<SubscriptionQuoteDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetQuote(
        [FromQuery] Guid lotId,
        [FromQuery] string? planType = "Random",
        [FromQuery] DateTime? startDate = null,
        [FromQuery] int months = 1,
        CancellationToken cancellationToken = default)
    {
        var startUtc = (startDate ?? DateTime.UtcNow).ToUniversalTime();
        var normalizedPlanType = string.IsNullOrWhiteSpace(planType) ? "Random" : planType;
        var result = await _sender.Send(
            new GetSubscriptionQuoteQuery(lotId, normalizedPlanType, startUtc, months),
            cancellationToken);

        return Ok(ApiResponse<SubscriptionQuoteDto>.Ok(result));
    }

    /// <summary>
    /// Registers a new monthly parking subscription (Random slot only) in Pending status.
    /// </summary>
    /// <param name="request">Subscription registration payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created subscription DTO with its pending payment order ID.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<SubscriptionDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateSubscription(
        [FromBody] CreateSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var normalizedPlanType = string.IsNullOrWhiteSpace(request.PlanType) ? "Random" : request.PlanType;
        var command = new CreateSubscriptionCommand(
            userId,
            request.ParkingLotId,
            normalizedPlanType,
            null,
            request.PlateNumber,
            request.VehicleType,
            request.StartDate,
            request.Months);

        var result = await _sender.Send(command, cancellationToken);

        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<SubscriptionDto>.Ok(result, ErrorCodes.MSG_SUBSCRIPTION_PENDING_CREATED));
    }

    /// <summary>
    /// Retrieves paginated monthly subscriptions owned by the authenticated user.
    /// </summary>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Page size (max 50).</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated list of monthly subscriptions.</returns>
    [HttpGet("me")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<SubscriptionDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMySubscriptions(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] SubscriptionStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        var result = await _sender.Send(
            new GetMySubscriptionsQuery(userId, page, pageSize, status),
            cancellationToken);

        return Ok(ApiResponse<PagedResult<SubscriptionDto>>.Ok(result));
    }

    /// <summary>
    /// Retrieves a specific monthly subscription by ID.
    /// </summary>
    /// <param name="id">Subscription identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Subscription details.</returns>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<SubscriptionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSubscriptionById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var result = await _sender.Send(new GetSubscriptionByIdQuery(id, userId), cancellationToken);
        return Ok(ApiResponse<SubscriptionDto>.Ok(result));
    }

    /// <summary>
    /// Creates a pending renewal order to extend an active or expired monthly subscription.
    /// </summary>
    /// <param name="id">Subscription identifier.</param>
    /// <param name="request">Renewal request containing number of months.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created pending renewal order DTO.</returns>
    [HttpPost("{id:guid}/renew")]
    [ProducesResponseType(typeof(ApiResponse<SubscriptionOrderDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RenewSubscription(
        Guid id,
        [FromBody] RenewSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var result = await _sender.Send(
            new RenewSubscriptionCommand(id, userId, request.Months),
            cancellationToken);

        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<SubscriptionOrderDto>.Ok(result, ErrorCodes.MSG_SUBSCRIPTION_RENEWAL_CREATED));
    }

    /// <summary>
    /// Confirms payment for a subscription registration or renewal order.
    /// </summary>
    /// <param name="orderId">Subscription order identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated subscription DTO.</returns>
    [HttpPost("orders/{orderId:guid}/confirm-payment")]
    [ProducesResponseType(typeof(ApiResponse<SubscriptionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ConfirmOrderPayment(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var result = await _sender.Send(
            new ConfirmSubscriptionOrderCommand(orderId, UserId: userId),
            cancellationToken);

        return Ok(ApiResponse<SubscriptionDto>.Ok(result, ErrorCodes.MSG_SUBSCRIPTION_CONFIRMED));
    }

    /// <summary>
    /// Cancels a pending or not-yet-started active monthly subscription, releases any held fixed slot,
    /// and settles refundable payments according to the cancellation window rules.
    /// </summary>
    /// <param name="id">Subscription identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Cancelled subscription DTO including refund outcome when settled.</returns>
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<SubscriptionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CancelSubscription(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new CancelSubscriptionCommand(id, GetLotCaller()), cancellationToken);
        return Ok(ApiResponse<SubscriptionDto>.Ok(result, ErrorCodes.MSG_SUBSCRIPTION_CANCELLED));
    }
}
