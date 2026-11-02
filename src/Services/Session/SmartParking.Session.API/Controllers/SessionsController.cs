using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Session.API.Controllers.Base;
using SmartParking.Session.API.DTOs;
using SmartParking.Session.API.Models;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionDetailById;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionImage;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Session.API.Controllers;

/// <summary>
/// Manages vehicle parking sessions including AI plate recognition, check-in, check-out, and history tracking.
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

        if (request.LotId.HasValue)
        {
            await EnsureStaffLotAssignmentAsync(request.LotId, cancellationToken);
        }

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
    /// <param name="lotId">Optional parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing the active parking session if found.</returns>
    [HttpGet("active-lookup")]
    [ProducesResponseType(typeof(ApiResponse<ParkingSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> LookupActiveSession(
        [FromQuery] string? plate,
        [FromQuery] string? slotCode = null,
        [FromQuery] Guid? lotId = null,
        CancellationToken cancellationToken = default)
    {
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
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [ProducesResponseType(typeof(ApiResponse<ParkingSessionDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ConfirmCheckIn(
        [FromForm] CheckInFormRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureStaffLotAssignmentAsync(request.LotId, cancellationToken);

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
    /// <param name="request">Check-out multipart form request containing exit license plate, slot, fee, and images.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing the finalized ParkingSessionDto.</returns>
    [HttpPost("check-out")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [ProducesResponseType(typeof(ApiResponse<ParkingSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ConfirmCheckOut(
        [FromForm] CheckOutFormRequest request,
        CancellationToken cancellationToken = default)
    {
        await EnsureStaffLotAssignmentAsync(request.LotId, cancellationToken);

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
                StaffName: request.StaffName ?? GetUserName()),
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
    /// <param name="lotId">Optional parking lot ID filter.</param>
    /// <param name="page">Page number (defaults to 1).</param>
    /// <param name="pageSize">Page size (defaults to 20).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing a paged collection of parking sessions.</returns>
    [HttpGet("history")]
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
        var isStaff = string.Equals(GetUserRole(), "Staff", StringComparison.OrdinalIgnoreCase);
        if (isStaff)
        {
            await EnsureStaffLotAssignmentAsync(lotId, cancellationToken);
        }
        else if (lotId.HasValue)
        {
            await EnsureStaffLotAssignmentAsync(lotId, cancellationToken);
        }

        var result = await Sender.Send(
            new GetSessionHistoryQuery(search, status, lotId, page, pageSize),
            cancellationToken);

        return Ok(ApiResponse<PagedSessionHistoryDto>.Ok(result));
    }

    /// <summary>
    /// Retrieves detailed information for a specific parking session including entry/exit metadata and staff notes.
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
        var result = await Sender.Send(
            new GetSessionDetailByIdQuery(sessionId),
            cancellationToken);

        return Ok(ApiResponse<ParkingSessionDetailDto>.Ok(result));
    }

    /// <summary>
    /// Streams a stored image associated with a parking session (e.g., entry-full, entry-plate, exit-full, exit-plate).
    /// Allowed anonymously so that standard HTML img tags can render session photos via secure unguessable session GUID.
    /// </summary>
    /// <param name="sessionId">The unique identifier of the parking session.</param>
    /// <param name="imageType">The image type descriptor.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A file stream result containing the image binary and MIME type.</returns>
    [HttpGet("{sessionId:guid}/images/{imageType}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSessionImage(
        Guid sessionId,
        string imageType,
        CancellationToken cancellationToken = default)
    {
        var storedImage = await Sender.Send(
            new GetSessionImageQuery(sessionId, imageType),
            cancellationToken);

        return File(storedImage.Bytes, storedImage.ContentType);
    }

    /// <summary>
    /// Validates whether the authenticated user has appropriate permissions and whether a staff member has an active assignment to operate at the specified parking lot.
    /// </summary>
    /// <param name="lotId">The parking lot ID to validate against.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <exception cref="UnauthorizedException">The caller is not signed in (401).</exception>
    /// <exception cref="ForbiddenException">A staff member is not on duty at the lot (403, STAFF_NOT_ASSIGNED_TO_LOT).</exception>
    private async Task EnsureStaffLotAssignmentAsync(Guid? lotId, CancellationToken ct)
    {
        var userId = GetUserId();
        var role = GetUserRole();

        if (!userId.HasValue || string.IsNullOrEmpty(role))
        {
            throw new UnauthorizedException("Người dùng chưa được xác thực danh tính.");
        }

        var isStaff = string.Equals(role, "Staff", StringComparison.OrdinalIgnoreCase);
        if (!isStaff) return;

        if (!lotId.HasValue || lotId.Value == Guid.Empty)
        {
            throw new ForbiddenException(SessionMessages.StaffNotAssignedToLot, ErrorCodes.StaffNotAssignedToLot);
        }

        var check = await _parkingLotGateway.CheckStaffLotAssignmentAsync(userId.Value, lotId.Value, ct);
        if (!check.IsAssigned)
        {
            throw new ForbiddenException(check.Message ?? SessionMessages.StaffNotAssignedToLot, ErrorCodes.StaffNotAssignedToLot);
        }
    }
}
