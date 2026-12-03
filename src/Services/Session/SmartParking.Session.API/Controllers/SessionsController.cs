using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using SmartParking.Session.API.Controllers.Base;
using SmartParking.Session.API.DTOs;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Images;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.EnsureAccess;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionDetailById;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;
using SmartParking.Session.Application.Features.Sessions.Queries.GetMyActiveSessions;
using SmartParking.Session.Application.Features.Sessions.Queries.GetMyVehicleParkingHistory;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionImage;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionTicket;
using SmartParking.Session.Application.Features.Sessions.Commands.UploadLostTicketDocuments;
using SmartParking.Session.Application.Features.Sessions.Queries.GetLostTicketDocument;
using SmartParking.Session.Application.Features.Sessions.Queries.ListLostTicketDocuments;
using SmartParking.Session.Application.Features.Sessions.Queries.LookupBookingForCheckIn;
using SmartParking.Session.Application.Features.Violations;
using SmartParking.Session.Domain.Enums;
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
    public SessionsController(ISender sender) : base(sender)
    {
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
            throw new BadRequestException(ErrorCodes.MSG_INVALID_IMAGE_UPLOAD, ErrorCodes.CODE_VALIDATION_FAILED);
        }

        // Recognition matches active sessions, so an operator without a lot would see other lots' vehicles.
        await Sender.Send(
            new EnsureLotAccessCommand(GetUserId(), GetUserRole(), request.LotId, LotIdRequired: true),
            cancellationToken);

        await using var ms = new MemoryStream();
        await request.Image.CopyToAsync(ms, cancellationToken);

        var result = await Sender.Send(
            new RecognizeVehicleCommand(
                ms.ToArray(),
                request.Image.ContentType ?? "image/jpeg",
                request.Mode ?? "checkin",
                request.LotId,
                GetUserId()),
            cancellationToken);

        return Ok(ApiResponse<RecognitionResponseDto>.Ok(result, ErrorCodes.MSG_RECOGNITION_SUCCESS));
    }

    /// <summary>
    /// Looks up an active parking session by walk-in ticket number, license plate or slot code.
    /// </summary>
    /// <param name="plate">The vehicle license plate string.</param>
    /// <param name="slotCode">Optional slot code identifier.</param>
    /// <param name="lotId">Parking lot ID; required for Staff and Manager, optional for Admin.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <param name="ticket">Walk-in ticket number (whole session code or its last six characters); when given, only the ticket is used. Last so existing positional callers keep compiling.</param>
    /// <returns>An action result containing the active parking session if found.</returns>
    [HttpGet("active-lookup")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [ProducesResponseType(typeof(ApiResponse<ParkingSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> LookupActiveSession(
        [FromQuery] string? plate,
        [FromQuery] string? slotCode = null,
        [FromQuery] Guid? lotId = null,
        CancellationToken cancellationToken = default,
        [FromQuery] string? ticket = null)
    {
        await Sender.Send(
            new EnsureLotAccessCommand(GetUserId(), GetUserRole(), lotId, LotIdRequired: true),
            cancellationToken);

        var session = await Sender.Send(
            new GetActiveSessionByPlateQuery(plate, slotCode, lotId, ticket),
            cancellationToken);

        if (session == null)
        {
            throw new NotFoundException(ErrorCodes.MSG_SESSION_NOT_FOUND);
        }

        return Ok(ApiResponse<ParkingSessionDto>.Ok(session));
    }

    /// <summary>
    /// Looks up whether a vehicle plate currently has an active reservation (Hourly or Monthly) at a parking lot
    /// so check-in operators see the ticket type and reserved slot even on manual plate edits.
    /// </summary>
    /// <param name="plate">The vehicle license plate string.</param>
    /// <param name="lotId">Parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing booking match status, slot code, and ticket type.</returns>
    [HttpGet("booking-lookup")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [ProducesResponseType(typeof(ApiResponse<BookingCheckInLookupDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> LookupBookingForCheckIn(
        [FromQuery] string? plate,
        [FromQuery] Guid? lotId = null,
        CancellationToken cancellationToken = default)
    {
        await Sender.Send(
            new EnsureLotAccessCommand(GetUserId(), GetUserRole(), lotId, LotIdRequired: true),
            cancellationToken);

        var result = await Sender.Send(
            new LookupBookingForCheckInQuery(plate ?? string.Empty, lotId),
            cancellationToken);

        return Ok(ApiResponse<BookingCheckInLookupDto>.Ok(result));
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
        await Sender.Send(
            new EnsureLotAccessCommand(GetUserId(), GetUserRole(), request.LotId, LotIdRequired: false),
            cancellationToken);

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
            fullImageBytes = SessionImageFormat.TryDecodeDataUrl(request.FullImageDataUrl, out var parsedMime);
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
        await Sender.Send(
            new EnsureLotAccessCommand(GetUserId(), GetUserRole(), request.LotId, LotIdRequired: true),
            cancellationToken);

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
            fullImageBytes = SessionImageFormat.TryDecodeDataUrl(request.FullImageDataUrl, out var parsedMime);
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
                ConfirmPlateMismatch: request.ConfirmPlateMismatch,
                ExitTicketCode: request.ExitTicketCode,
                LostTicketReason: request.LostTicketReason,
                LostTicketDocumentIds: request.LostTicketDocumentIds),
            cancellationToken);

        var message = session.FeePendingReconciliation == true
            ? $"Đã cho xe {session.ExitLicensePlate} ra bãi. Đang đối soát phí đặt trước/vé tháng (Booking Service tạm gián đoạn)."
            : (session.SlotReleased == false
                ? $"Đã cho xe {session.ExitLicensePlate} ra bãi • {session.TotalFeeVnd:N0} ₫ (Đang chờ đồng bộ giải phóng ô đỗ)."
                : $"Đã cho xe {session.ExitLicensePlate} ra bãi • {session.TotalFeeVnd:N0} ₫");

        return Ok(ApiResponse<ParkingSessionDto>.Ok(session, message));
    }

    /// <summary>Uploads encrypted identity document images for an active lost-ticket session.</summary>
    /// <param name="sessionId">The active parking session.</param><param name="request">Multipart image files.</param><param name="cancellationToken">Cancellation token.</param><returns>Created document ids in the standard API response.</returns>
    [HttpPost("{sessionId:guid}/lost-ticket-documents")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(16 * 1024 * 1024)]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<Guid>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UploadLostTicketDocuments(Guid sessionId, [FromForm] LostTicketDocumentUploadRequest request, CancellationToken cancellationToken = default)
    {
        await Sender.Send(new EnsureSessionAccessCommand(GetUserId(), GetUserRole(), sessionId), cancellationToken);
        var userId = GetUserId();
        if (!userId.HasValue) throw new UnauthorizedException(SessionMessages.Forbidden);
        if (request.Files is not { Count: >= 1 and <= 3 } || request.Files.Any(x => x.Length == 0 || x.Length > 5 * 1024 * 1024))
            throw new BadRequestException(SessionMessages.LostTicketDocumentUploadInvalid);
        var files = new List<byte[]>(request.Files.Count);
        foreach (var file in request.Files)
        {
            await using var stream = new MemoryStream();
            await file.CopyToAsync(stream, cancellationToken);
            files.Add(stream.ToArray());
        }
        var config = HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        var retentionDays = config.GetValue<int?>("LostTicketDocuments:RetentionDays") ?? 30;
        var ids = await Sender.Send(new UploadLostTicketDocumentsCommand(sessionId, files, userId.Value, GetUserRole() ?? "", retentionDays), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<Guid>>.Ok(ids));
    }

    /// <summary>Streams a decrypted, unexpired lost-ticket identity document image.</summary>
    /// <param name="sessionId">Owning parking session.</param><param name="documentId">Document identifier.</param><param name="cancellationToken">Cancellation token.</param><returns>Image bytes and stored image content type.</returns>
    [HttpGet("{sessionId:guid}/lost-ticket-documents/{documentId:guid}")]
    [Authorize(Roles = "Staff,Manager,Admin")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLostTicketDocument(Guid sessionId, Guid documentId, CancellationToken cancellationToken = default)
    {
        await Sender.Send(new EnsureSessionAccessCommand(GetUserId(), GetUserRole(), sessionId), cancellationToken);
        var userId = GetUserId();
        if (!userId.HasValue) throw new UnauthorizedException(SessionMessages.Forbidden);
        var image = await Sender.Send(new GetLostTicketDocumentQuery(sessionId, documentId, userId.Value, GetUserRole() ?? ""), cancellationToken);
        return File(image.Bytes, image.ContentType);
    }

    /// <summary>Lists the lost-ticket identity document photos of a session, without image bytes.</summary>
    /// <param name="sessionId">Owning parking session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Photo metadata in upload order, in the standard API response.</returns>
    [HttpGet("{sessionId:guid}/lost-ticket-documents")]
    [Authorize(Roles = "Staff,Manager,Admin")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LostTicketDocumentListItemDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListLostTicketDocuments(Guid sessionId, CancellationToken cancellationToken = default)
    {
        await Sender.Send(new EnsureSessionAccessCommand(GetUserId(), GetUserRole(), sessionId), cancellationToken);
        var userId = GetUserId();
        if (!userId.HasValue) throw new UnauthorizedException(SessionMessages.Forbidden);
        var items = await Sender.Send(new ListLostTicketDocumentsQuery(sessionId, userId.Value, GetUserRole() ?? ""), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<LostTicketDocumentListItemDto>>.Ok(items));
    }

    /// <summary>
    /// Retrieves paginated parking session history with optional plate/slot search, status filtering, and sorting.
    /// </summary>
    /// <param name="search">Optional search query for license plate or slot code.</param>
    /// <param name="status">Optional status filter (e.g., 'active', 'completed', or 'LostTicket' for sessions with a lost-ticket report).</param>
    /// <param name="lotId">Parking lot ID filter; required for Staff and Manager, optional for Admin.</param>
    /// <param name="page">Page number (defaults to 1).</param>
    /// <param name="pageSize">Page size (defaults to 20).</param>
    /// <param name="sortBy">Optional sort column (entryTime, exitTime, duration, fee).</param>
    /// <param name="sortDir">Optional sort direction (asc, desc).</param>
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
        CancellationToken cancellationToken = default,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDir = null)
    {
        await Sender.Send(
            new EnsureLotAccessCommand(GetUserId(), GetUserRole(), lotId, LotIdRequired: true),
            cancellationToken);

        var result = await Sender.Send(
            new GetSessionHistoryQuery(search, status, lotId, page, pageSize, sortBy, sortDir),
            cancellationToken);

        return Ok(ApiResponse<PagedSessionHistoryDto>.Ok(result));
    }

    /// <summary>Lists the active parking sessions of the current vehicle owner.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Open sessions visible only to their authenticated owner.</returns>
    [HttpGet("mine/active")]
    public async Task<IActionResult> GetMyActiveSessions(CancellationToken cancellationToken)
    {
        if (GetUserId() is not { } userId) return Unauthorized();
        var sessions = await Sender.Send(new GetMyActiveSessionsQuery(userId), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<MyActiveSessionDto>>.Ok(sessions));
    }

    /// <summary>Lists the signed-in owner's completed sessions for a vehicle.</summary>
    /// <param name="plate">Vehicle license plate.</param>
    /// <param name="page">One-based page number.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of the owner's previous stays for the requested plate.</returns>
    [HttpGet("mine/history")]
    public async Task<IActionResult> GetMyVehicleParkingHistory(
        [FromQuery] string plate,
        [FromQuery] int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (GetUserId() is not { } userId) return Unauthorized();
        var history = await Sender.Send(new GetMyVehicleParkingHistoryQuery(userId, plate, page), cancellationToken);
        return Ok(ApiResponse<MyVehicleParkingHistoryDto>.Ok(history));
    }

    /// <summary>
    /// Gets the parking ticket of a session, to show or print for a walk-in driver (US-5.5). Same access rule as the
    /// session detail.
    /// </summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The ticket: number, plate, slot, entry time, ticket type and the prices locked at entry.</returns>
    [HttpGet("{sessionId:guid}/ticket")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [ProducesResponseType(typeof(ApiResponse<SessionTicketDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSessionTicket(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        await Sender.Send(
            new EnsureSessionAccessCommand(GetUserId(), GetUserRole(), sessionId),
            cancellationToken);

        var ticket = await Sender.Send(new GetSessionTicketQuery(sessionId), cancellationToken);
        return Ok(ApiResponse<SessionTicketDto>.Ok(ticket, SessionMessages.TicketSuccess));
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
        await Sender.Send(
            new EnsureSessionAccessCommand(GetUserId(), GetUserRole(), sessionId),
            cancellationToken);

        var result = await Sender.Send(
            new GetSessionDetailByIdQuery(sessionId, GetUserRole()),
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
        await Sender.Send(
            new EnsureSessionAccessCommand(GetUserId(), GetUserRole(), sessionId),
            cancellationToken);

        var storedImage = await Sender.Send(
            new GetSessionImageQuery(sessionId, imageType),
            cancellationToken);

        return File(storedImage.Bytes, storedImage.ContentType);
    }

    /// <summary>
    /// Releases the assigned slot after staff confirms that the vehicle parked in a different slot.
    /// </summary>
    /// <param name="request">Lot, observed slot, confirmed session and assignment, plate and optional notes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completed wrong-slot violation with the original assignment released.</returns>
    [HttpPost("violations/wrong-slot")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [ProducesResponseType(typeof(ApiResponse<SlotViolationDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReportWrongSlot(
        [FromBody] ReportWrongSlotRequest request,
        CancellationToken cancellationToken = default)
    {
        await Sender.Send(
            new EnsureLotAccessCommand(GetUserId(), GetUserRole(), request.ParkingLotId, LotIdRequired: true),
            cancellationToken);

        var result = await Sender.Send(
            new ReportWrongSlotCommand(
                request.ParkingLotId,
                request.MisplacedSlotCode,
                request.LicensePlate,
                GetUserId() ?? Guid.Empty,
                GetUserName(),
                request.Notes,
                request.ExpectedSessionId,
                request.ExpectedSlotCode),
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, ApiResponse<SlotViolationDto>.Ok(result, "Đã gỡ ô đã cấp và ghi nhận phạt."));
    }

    /// <summary>
    /// Confirms that staff has physically relocated the wrong-slot vehicle into its assigned penalty-zone slot (Step 2).
    /// </summary>
    /// <param name="violationId">Violation record identifier.</param>
    /// <param name="lotId">Optional parking lot identifier for operator access check.</param>
    /// <param name="request">Optional confirmation notes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="SlotViolationDto"/>.</returns>
    [HttpPost("violations/{violationId:guid}/confirm-relocation")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [ProducesResponseType(typeof(ApiResponse<SlotViolationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmRelocation(
        Guid violationId,
        [FromQuery] Guid? lotId = null,
        [FromBody] ConfirmRelocationRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        if (lotId.HasValue)
        {
            await Sender.Send(
                new EnsureLotAccessCommand(GetUserId(), GetUserRole(), lotId, LotIdRequired: true),
                cancellationToken);
        }

        var result = await Sender.Send(
            new ConfirmRelocationCommand(
                violationId,
                GetUserId() ?? Guid.Empty,
                GetUserName(),
                request?.Notes),
            cancellationToken);

        return Ok(ApiResponse<SlotViolationDto>.Ok(result, "Đã xác nhận di dời xe vào khu vực phạt."));
    }

    /// <summary>
    /// Cancels a pending wrong-slot report and releases the held penalty-zone slot.
    /// </summary>
    /// <param name="violationId">Violation record identifier.</param>
    /// <param name="lotId">Optional parking lot identifier for operator access check.</param>
    /// <param name="request">Optional cancellation reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="SlotViolationDto"/>.</returns>
    [HttpPost("violations/{violationId:guid}/cancel")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [ProducesResponseType(typeof(ApiResponse<SlotViolationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelWrongSlotReport(
        Guid violationId,
        [FromQuery] Guid? lotId = null,
        [FromBody] CancelWrongSlotReportRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        if (lotId.HasValue)
        {
            await Sender.Send(
                new EnsureLotAccessCommand(GetUserId(), GetUserRole(), lotId, LotIdRequired: true),
                cancellationToken);
        }

        var result = await Sender.Send(
            new CancelWrongSlotReportCommand(
                violationId,
                GetUserId() ?? Guid.Empty,
                GetUserName(),
                request?.Reason),
            cancellationToken);

        return Ok(ApiResponse<SlotViolationDto>.Ok(result, "Đã hủy báo cáo đậu sai vị trí và giải phóng ô phạt."));
    }

    /// <summary>
    /// Lists wrong-slot violation and relocation records for a parking lot.
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="status">Optional relocation status filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="type">Optional violation type filter.</param>
    /// <returns>List of <see cref="SlotViolationDto"/>.</returns>
    [HttpGet("violations")]
    [Authorize(Roles = SessionRoles.LotOperators)]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<SlotViolationDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSlotViolations(
        [FromQuery] Guid lotId,
        [FromQuery] ViolationRelocationStatus? status = null,
        CancellationToken cancellationToken = default,
        [FromQuery] ViolationType? type = null)
    {
        await Sender.Send(
            new EnsureLotAccessCommand(GetUserId(), GetUserRole(), lotId, LotIdRequired: true),
            cancellationToken);

        var result = await Sender.Send(new GetSlotViolationsQuery(lotId, status, type), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<SlotViolationDto>>.Ok(result));
    }

    /// <summary>
    /// Lists wrong-slot violation and relocation records for a specific parking session.
    /// </summary>
    /// <param name="sessionId">Parking session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="SlotViolationDto"/>.</returns>
    [HttpGet("{sessionId:guid}/violations")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<SlotViolationDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSessionViolations(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        await Sender.Send(
            new EnsureSessionAccessCommand(GetUserId(), GetUserRole(), sessionId),
            cancellationToken);

        var result = await Sender.Send(new GetSessionViolationsQuery(sessionId), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<SlotViolationDto>>.Ok(result));
    }
}
