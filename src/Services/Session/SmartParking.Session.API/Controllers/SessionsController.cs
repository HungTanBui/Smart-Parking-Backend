using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Session.API.Models;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionDetailById;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionImage;

namespace SmartParking.Session.API.Controllers;

[ApiController]
[Route("api/v1/sessions")]
[Authorize]
public class SessionsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;

    public SessionsController(ISender sender, IParkingLotGrpcGateway parkingLotGateway)
    {
        _sender = sender;
        _parkingLotGateway = parkingLotGateway;
    }

    /// <summary>
    /// Scans a vehicle image via AI Vision Service to recognize the license plate and match against existing parking sessions.
    /// </summary>
    /// <param name="request">Vehicle recognition request with uploaded image file, mode ('checkin' or 'checkout'), and optional lotId.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>An action result containing recognition details and matching active session.</returns>
    [HttpPost("recognize")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> RecognizeVehicle(
        [FromForm] RecognizeVehicleFormRequest request,
        CancellationToken cancellationToken = default)
    {
        var image = request.Image ?? Request.Form.Files.FirstOrDefault();
        if (image == null || image.Length == 0)
        {
            return BadRequest(ApiResponse<object>.Fail("Vui lòng tải lên tệp ảnh hợp lệ."));
        }

        if (request.LotId.HasValue)
        {
            var authError = await ValidateStaffLotAssignmentAsync(request.LotId, cancellationToken);
            if (authError != null) return authError;
        }

        await using var ms = new MemoryStream();
        await image.CopyToAsync(ms, cancellationToken);

        var result = await _sender.Send(
            new RecognizeVehicleCommand(
                ms.ToArray(),
                image.ContentType ?? "image/jpeg",
                request.Mode,
                request.LotId),
            cancellationToken);

        return Ok(ApiResponse<RecognitionResponseDto>.Ok(result, "Xử lý nhận diện ảnh hoàn tất."));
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
    public async Task<IActionResult> LookupActiveSession(
        [FromQuery] string? plate,
        [FromQuery] string? slotCode = null,
        [FromQuery] Guid? lotId = null,
        CancellationToken cancellationToken = default)
    {
        var session = await _sender.Send(
            new GetActiveSessionByPlateQuery(plate, slotCode, lotId),
            cancellationToken);

        if (session == null)
        {
            return NotFound(ApiResponse<object>.Fail("Không tìm thấy phiên đỗ xe đang hoạt động."));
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
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> ConfirmCheckIn(
        [FromForm] CheckInFormRequest request,
        CancellationToken cancellationToken = default)
    {
        var authError = await ValidateStaffLotAssignmentAsync(request.LotId, cancellationToken);
        if (authError != null) return authError;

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

        var session = await _sender.Send(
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
                StaffUserId: GetCurrentUserId(),
                StaffName: request.StaffName ?? GetCurrentUserName()),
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
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> ConfirmCheckOut(
        [FromForm] CheckOutFormRequest request,
        CancellationToken cancellationToken = default)
    {
        var authError = await ValidateStaffLotAssignmentAsync(request.LotId, cancellationToken);
        if (authError != null) return authError;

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

        var session = await _sender.Send(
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
                StaffUserId: GetCurrentUserId(),
                StaffName: request.StaffName ?? GetCurrentUserName()),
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
    public async Task<IActionResult> GetSessionHistory(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] Guid? lotId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var isStaff = string.Equals(GetCurrentUserRole(), "Staff", StringComparison.OrdinalIgnoreCase);
        if (isStaff)
        {
            var authError = await ValidateStaffLotAssignmentAsync(lotId, cancellationToken);
            if (authError != null) return authError;
        }
        else if (lotId.HasValue)
        {
            var authError = await ValidateStaffLotAssignmentAsync(lotId, cancellationToken);
            if (authError != null) return authError;
        }

        var result = await _sender.Send(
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
    public async Task<IActionResult> GetSessionDetail(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(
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
    public async Task<IActionResult> GetSessionImage(
        Guid sessionId,
        string imageType,
        CancellationToken cancellationToken = default)
    {
        var storedImage = await _sender.Send(
            new GetSessionImageQuery(sessionId, imageType),
            cancellationToken);

        return File(storedImage.Bytes, storedImage.ContentType);
    }

    /// <summary>
    /// Extracts the authenticated user's unique identifier from claims.
    /// </summary>
    /// <returns>The user's Guid if present, otherwise null.</returns>
    private Guid? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var guid) ? guid : null;
    }

    /// <summary>
    /// Extracts the display name of the authenticated user from claims.
    /// </summary>
    /// <returns>The user's display name or fallback identifier.</returns>
    private string? GetCurrentUserName()
    {
        return User.FindFirstValue(ClaimTypes.Name) ??
               User.FindFirstValue("name") ??
               User.FindFirstValue(ClaimTypes.GivenName);
    }

    /// <summary>
    /// Extracts the security role of the authenticated user from claims.
    /// </summary>
    /// <returns>The user's role string or null.</returns>
    private string? GetCurrentUserRole()
    {
        return User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role");
    }

    /// <summary>
    /// Validates whether the authenticated user has appropriate permissions and whether a staff member has an active assignment to operate at the specified parking lot.
    /// </summary>
    /// <param name="lotId">The parking lot ID to validate against.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A 401 Unauthorized or 403 Forbidden IActionResult if unauthorized, or null if authorized.</returns>
    private async Task<IActionResult?> ValidateStaffLotAssignmentAsync(Guid? lotId, CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var role = GetCurrentUserRole();

        if (!userId.HasValue || string.IsNullOrEmpty(role))
        {
            return StatusCode(StatusCodes.Status401Unauthorized, ApiResponse<object>.Fail("Người dùng chưa được xác thực danh tính."));
        }

        var isStaff = string.Equals(role, "Staff", StringComparison.OrdinalIgnoreCase);
        if (!isStaff) return null;

        if (!lotId.HasValue || lotId.Value == Guid.Empty)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail("Nhân viên không có quyền trực ca hoặc chưa chỉ định bãi đỗ xe hợp lệ (STAFF_NOT_ASSIGNED_TO_LOT)."));
        }

        var check = await _parkingLotGateway.CheckStaffLotAssignmentAsync(userId.Value, lotId.Value, ct);
        if (!check.IsAssigned)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(check.Message ?? "Nhân viên không được phân công trực tại bãi đỗ xe này (STAFF_NOT_ASSIGNED_TO_LOT)."));
        }

        return null;
    }
}

/// <summary>
/// Form request payload for vehicle image recognition.
/// </summary>
public class RecognizeVehicleFormRequest
{
    /// <summary>
    /// The uploaded vehicle image file.
    /// </summary>
    public IFormFile? Image { get; set; }

    /// <summary>
    /// The recognition mode ('checkin' or 'checkout').
    /// </summary>
    public string Mode { get; set; } = "checkin";

    /// <summary>
    /// Optional parking lot ID to scope recognition and staff authorization.
    /// </summary>
    public Guid? LotId { get; set; }
}

public class CheckInFormRequest
{
    public string LicensePlate { get; set; } = string.Empty;
    public string AssignedSlot { get; set; } = string.Empty;
    public double Confidence { get; set; }
    public IFormFile? FullImage { get; set; }
    public string? FullImageDataUrl { get; set; }
    public string? CroppedPlateDataUrl { get; set; }
    public string? BodyType { get; set; }
    public Guid? LotId { get; set; }
    public string? StaffName { get; set; }
}

public class CheckOutFormRequest
{
    public Guid? SessionId { get; set; }
    public Guid? LotId { get; set; }
    public string? EntryLicensePlate { get; set; }
    public string ExitLicensePlate { get; set; } = string.Empty;
    public string? AssignedSlot { get; set; }
    public double Confidence { get; set; }
    public long? TotalFee { get; set; }
    public IFormFile? FullImage { get; set; }
    public string? FullImageDataUrl { get; set; }
    public string? CroppedPlateDataUrl { get; set; }
    public string? StaffName { get; set; }
}
