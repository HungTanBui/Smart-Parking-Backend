using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Session.API.Controllers.Base;
using SmartParking.Session.API.DTOs;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionAccessInfo;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionDetailById;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionImage;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Session.API.Controllers;

/// <summary>
/// Manages vehicle parking sessions including AI plate recognition, check-in, check-out, and history tracking.
/// Desk actions are for lot operators at their own lot; customers may only read their own sessions.
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1/sessions")]
public class SessionsController : ApiControllerBase
{
    private readonly IParkingLotGrpcGateway _parkingLotGateway;

    public SessionsController(ISender sender, IParkingLotGrpcGateway parkingLotGateway) : base(sender)
    {
        _parkingLotGateway = parkingLotGateway;
    }

    /// <summary>
    /// Scans a vehicle image via AI Vision Service to recognize the license plate and match against existing parking sessions.
    /// </summary>
    /// <param name="request">The vehicle recognition form request containing image, mode, and optional lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing recognition details and matching active session.</returns>
    [HttpPost("recognize")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [ProducesResponseType(typeof(ApiResponse<RecognitionResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RecognizeVehicle(
        [FromForm] RecognizeVehicleRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request?.Image == null || request.Image.Length == 0)
        {
            throw new BadRequestException(SessionMessages.InvalidImageUpload, CommonErrorCodes.ValidationError);
        }

        // Recognition matches active sessions, so an operator without a lot would see other lots' vehicles.
        await EnsureLotAccessAsync(request.LotId, lotIdRequired: true, cancellationToken);

        await using var ms = new MemoryStream();
        await request.Image.CopyToAsync(ms, cancellationToken);

        var result = await Sender.Send(
            new RecognizeVehicleCommand(
                ms.ToArray(),
                request.Image.ContentType ?? "image/jpeg",
                request.Mode ?? "checkin",
                request.LotId),
            cancellationToken);

        return Ok(ApiResponse<RecognitionResponseDto>.Ok(result, SessionMessages.RecognitionSuccess));
    }

    /// <summary>
    /// Looks up an active parking session by license plate or slot code.
    /// </summary>
    /// <param name="plate">The vehicle license plate string.</param>
    /// <param name="slotCode">Optional slot code identifier.</param>
    /// <param name="lotId">Parking lot ID; required for Staff and Manager, optional for Admin.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing the active parking session if found.</returns>
    [HttpGet("active-lookup")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [ProducesResponseType(typeof(ApiResponse<ParkingSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> LookupActiveSession(
        [FromQuery] string? plate,
        [FromQuery] string? slotCode = null,
        [FromQuery] Guid? lotId = null,
        CancellationToken cancellationToken = default)
    {
        await EnsureLotAccessAsync(lotId, lotIdRequired: true, cancellationToken);

        var session = await Sender.Send(
            new GetActiveSessionByPlateQuery(plate, slotCode, lotId),
            cancellationToken);

        if (session == null)
        {
            throw new NotFoundException(SessionMessages.SessionNotFound);
        }

        return Ok(ApiResponse<ParkingSessionDto>.Ok(session));
    }

    /// <summary>
    /// Confirms vehicle check-in: persists full image and cropped plate, creates ParkingSession, and occupies the slot.
    /// </summary>
    /// <param name="request">Check-in multipart form request containing license plate, slot, confidence, images, and lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing the created ParkingSessionDto with 201 Created status.</returns>
    [HttpPost("check-in")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [ProducesResponseType(typeof(ApiResponse<ParkingSessionDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ConfirmCheckIn(
        [FromForm] CheckInFormRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureLotAccessAsync(request.LotId, lotIdRequired: false, cancellationToken);

        byte[]? fullImageBytes = null;
        string? contentType = null;

        if (request.FullImage != null && request.FullImage.Length > 0)
        {
            await using var ms = new MemoryStream();
            await request.FullImage.CopyToAsync(ms, cancellationToken);
            fullImageBytes = ms.ToArray();
            contentType = request.FullImage.ContentType;
        }
        else if (!string.IsNullOrWhiteSpace(request.FullImageDataUrl))
        {
            fullImageBytes = ConfirmCheckInCommandHandler.TryDecodeDataUrl(request.FullImageDataUrl, out var parsedMime);
            contentType = parsedMime;
        }

        var session = await Sender.Send(
            new ConfirmCheckInCommand(
                LicensePlate: request.LicensePlate,
                AssignedSlot: request.AssignedSlot,
                Confidence: request.Confidence,
                AutoAccepted: request.Confidence >= 90,
                FullImageBytes: fullImageBytes,
                FullImageContentType: contentType,
                CroppedPlateDataUrl: request.CroppedPlateDataUrl,
                BodyType: request.BodyType,
                ParkingLotId: request.LotId,
                StaffUserId: GetUserId(),
                StaffName: request.StaffName ?? GetUserName()),
            cancellationToken);

        return StatusCode(
            StatusCodes.Status201Created,
            ApiResponse<ParkingSessionDto>.Ok(session, $"Đã cho xe {session.EntryLicensePlate} vào bãi ({session.SlotCode})."));
    }

    /// <summary>
    /// Confirms vehicle check-out: persists exit images, computes fees, closes the session, and releases the slot.
    /// </summary>
    /// <param name="request">Check-out multipart form request containing exit license plate, slot, fee override, and images.
    /// The lot ID is required for Staff and Manager.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing the finalized ParkingSessionDto.</returns>
    [HttpPost("check-out")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [ProducesResponseType(typeof(ApiResponse<ParkingSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ConfirmCheckOut(
        [FromForm] CheckOutFormRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureLotAccessAsync(request.LotId, lotIdRequired: true, cancellationToken);

        byte[]? fullImageBytes = null;
        string? contentType = null;

        if (request.FullImage != null && request.FullImage.Length > 0)
        {
            await using var ms = new MemoryStream();
            await request.FullImage.CopyToAsync(ms, cancellationToken);
            fullImageBytes = ms.ToArray();
            contentType = request.FullImage.ContentType;
        }
        else if (!string.IsNullOrWhiteSpace(request.FullImageDataUrl))
        {
            fullImageBytes = ConfirmCheckInCommandHandler.TryDecodeDataUrl(request.FullImageDataUrl, out var parsedMime);
            contentType = parsedMime;
        }

        var session = await Sender.Send(
            new ConfirmCheckOutCommand(
                SessionId: request.SessionId,
                EntryLicensePlate: request.EntryLicensePlate ?? string.Empty,
                ExitLicensePlate: request.ExitLicensePlate,
                AssignedSlot: request.AssignedSlot,
                Confidence: request.Confidence,
                TotalFeeVnd: request.TotalFee,
                FullImageBytes: fullImageBytes,
                FullImageContentType: contentType,
                CroppedPlateDataUrl: request.CroppedPlateDataUrl,
                ParkingLotId: request.LotId,
                StaffUserId: GetUserId(),
                StaffName: request.StaffName ?? GetUserName(),
                CallerRole: GetUserRole(),
                FeeOverrideReason: request.FeeOverrideReason,
                ConfirmPlateMismatch: request.ConfirmPlateMismatch),
            cancellationToken);

        return Ok(ApiResponse<ParkingSessionDto>.Ok(
            session,
            $"Đã cho xe {session.ExitLicensePlate} ra bãi • {session.TotalFeeVnd:N0} ₫"));
    }

    /// <summary>
    /// Retrieves paginated parking session history with optional plate/slot search and status filtering.
    /// </summary>
    /// <param name="search">Optional search query for license plate or slot code.</param>
    /// <param name="status">Optional status filter (e.g., 'active', 'completed').</param>
    /// <param name="lotId">Parking lot ID filter; required for Staff and Manager, optional for Admin.</param>
    /// <param name="page">Page number (defaults to 1).</param>
    /// <param name="pageSize">Page size (defaults to 20).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing a paged collection of parking sessions.</returns>
    [HttpGet("history")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [ProducesResponseType(typeof(ApiResponse<PagedSessionHistoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSessionHistory(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] Guid? lotId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        await EnsureLotAccessAsync(lotId, lotIdRequired: true, cancellationToken);

        var result = await Sender.Send(
            new GetSessionHistoryQuery(search, status, lotId, page, pageSize),
            cancellationToken);

        return Ok(ApiResponse<PagedSessionHistoryDto>.Ok(result));
    }

    /// <summary>
    /// Retrieves detailed information for a specific parking session including entry/exit metadata and staff notes.
    /// Staff and Manager see sessions of their lot, a customer sees only sessions of their own vehicles, Admin sees all.
    /// </summary>
    /// <param name="sessionId">The unique identifier of the parking session.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing detailed session information.</returns>
    [HttpGet("{sessionId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ParkingSessionDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSessionDetail(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        await EnsureSessionAccessAsync(sessionId, cancellationToken);

        var result = await Sender.Send(
            new GetSessionDetailByIdQuery(sessionId),
            cancellationToken);

        return Ok(ApiResponse<ParkingSessionDetailDto>.Ok(result));
    }

    /// <summary>
    /// Streams a stored image associated with a parking session (e.g., entry-full, entry-plate, exit-full, exit-plate).
    /// Same access rule as the session detail, because the photos show the plate.
    /// </summary>
    /// <param name="sessionId">The unique identifier of the parking session.</param>
    /// <param name="imageType">The image type descriptor.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A file stream result containing the image binary and MIME type.</returns>
    [HttpGet("{sessionId:guid}/images/{imageType}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSessionImage(
        Guid sessionId,
        string imageType,
        CancellationToken cancellationToken = default)
    {
        await EnsureSessionAccessAsync(sessionId, cancellationToken);

        var storedImage = await Sender.Send(
            new GetSessionImageQuery(sessionId, imageType),
            cancellationToken);

        return File(storedImage.Bytes, storedImage.ContentType);
    }

    /// <summary>
    /// Checks that the caller may operate at a parking lot: Admin always, Staff when assigned to the lot,
    /// Manager when they manage the lot, any other role never.
    /// </summary>
    /// <param name="lotId">The parking lot ID to validate against.</param>
    /// <param name="lotIdRequired">True when a missing lot ID is a bad request for Staff and Manager instead of a refusal.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <exception cref="UnauthorizedException">The caller is not signed in (401).</exception>
    /// <exception cref="BadRequestException">Staff or Manager sent no lot ID where it is required (400, LOT_ID_REQUIRED).</exception>
    /// <exception cref="ForbiddenException">The caller may not operate at the lot (403, STAFF_NOT_ASSIGNED_TO_LOT / LOT_NOT_MANAGED_BY_USER / FORBIDDEN).</exception>
    private async Task EnsureLotAccessAsync(Guid? lotId, bool lotIdRequired, CancellationToken ct)
    {
        var (userId, role) = RequireCaller();

        if (SessionRoles.Is(role, SessionRoles.Admin))
        {
            return;
        }

        var isStaff = SessionRoles.Is(role, SessionRoles.Staff);
        var isManager = SessionRoles.Is(role, SessionRoles.Manager);
        if (!isStaff && !isManager)
        {
            throw new ForbiddenException(SessionMessages.Forbidden, ErrorCodes.Forbidden);
        }

        if (!lotId.HasValue || lotId.Value == Guid.Empty)
        {
            if (lotIdRequired)
            {
                throw new BadRequestException(SessionMessages.LotIdRequired, ErrorCodes.LotIdRequired);
            }

            throw new ForbiddenException(SessionMessages.StaffNotAssignedToLot, ErrorCodes.StaffNotAssignedToLot);
        }

        if (isStaff)
        {
            var check = await _parkingLotGateway.CheckStaffLotAssignmentAsync(userId, lotId.Value, ct);
            if (!check.IsAssigned)
            {
                throw new ForbiddenException(
                    string.IsNullOrWhiteSpace(check.Message) ? SessionMessages.StaffNotAssignedToLot : check.Message,
                    ErrorCodes.StaffNotAssignedToLot);
            }

            return;
        }

        var managerCheck = await _parkingLotGateway.CheckLotManagerAsync(userId, lotId.Value, ct);
        if (managerCheck?.IsManager != true)
        {
            throw new ForbiddenException(
                string.IsNullOrWhiteSpace(managerCheck?.Message) ? SessionMessages.LotNotManagedByUser : managerCheck.Message,
                ErrorCodes.LotNotManagedByUser);
        }
    }

    /// <summary>
    /// Checks that the caller may read one session: Admin always, Staff/Manager when they may operate at the session's lot,
    /// a customer only when the session belongs to their registered vehicle.
    /// </summary>
    /// <param name="sessionId">The session ID.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <exception cref="UnauthorizedException">The caller is not signed in (401).</exception>
    /// <exception cref="ForbiddenException">Staff/Manager outside the session's lot, or an unknown role (403).</exception>
    /// <exception cref="NotFoundException">The session does not exist, or it is not the customer's own (404).</exception>
    private async Task EnsureSessionAccessAsync(Guid sessionId, CancellationToken ct)
    {
        var (userId, role) = RequireCaller();

        if (SessionRoles.Is(role, SessionRoles.Admin))
        {
            return;
        }

        var isOperator = SessionRoles.Is(role, SessionRoles.Staff) || SessionRoles.Is(role, SessionRoles.Manager);
        var isCustomer = SessionRoles.Is(role, SessionRoles.User);
        if (!isOperator && !isCustomer)
        {
            throw new ForbiddenException(SessionMessages.Forbidden, ErrorCodes.Forbidden);
        }

        var access = await Sender.Send(new GetSessionAccessInfoQuery(sessionId), ct);

        if (isOperator)
        {
            await EnsureLotAccessAsync(access.ParkingLotId, lotIdRequired: true, ct);
            return;
        }

        // 404 rather than 403 so a customer cannot learn which session IDs exist.
        if (access.OwnerUserId != userId)
        {
            throw new NotFoundException(SessionMessages.SessionDetailNotFound);
        }
    }

    /// <summary>
    /// Reads the caller's user ID and role from the token.
    /// </summary>
    /// <returns>The user ID and role.</returns>
    /// <exception cref="UnauthorizedException">The token has no user ID or role (401).</exception>
    private (Guid UserId, string Role) RequireCaller()
    {
        var userId = GetUserId();
        var role = GetUserRole();

        if (!userId.HasValue || string.IsNullOrEmpty(role))
        {
            throw new UnauthorizedException("Người dùng chưa được xác thực danh tính.");
        }

        return (userId.Value, role);
    }
}
