using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Vehicle.API.DTOs;
using SmartParking.Vehicle.API.Extensions;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.DeleteVehicleImage;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.OcrCertificate;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.RemoveVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.UploadVehicleImage;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetMyVehicles;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleById;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleImage;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.ResendVehicleShare;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.RevokeVehicleShare;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.ShareVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleShares;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.CheckShareRecipient;

using SmartParking.Vehicle.API.Controllers.Base;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Vehicle.API.Controllers;

/// <summary>
/// Vehicles of the signed-in user. Every role manages only its own vehicles;
/// a vehicle that does not exist or belongs to someone else returns 404.
/// Vehicles are identified by their Guid "id"; "vehicleCode" is for display only.
/// </summary>
[ApiController]
[Route("api/v1/vehicles")]
[Route("api/vehicles")]
[Authorize]
public class VehiclesController : ApiControllerBase
{
    // Multipart body limits: above the 5MB image / certificate rules so those return their own messages
    private const long MaxImageRequestBytes = 10 * 1024 * 1024;
    private const long MaxCertificateRequestBytes = 10 * 1024 * 1024;

    private readonly ISender _sender;

    public VehiclesController(ISender sender) : base(sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// My active vehicles, newest first.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<List<VehicleResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyVehicles(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var result = await _sender.Send(new GetMyVehiclesQuery(userId), cancellationToken);
        var response = result.Select(VehicleResponse.From).ToList();

        return Ok(ApiResponse<List<VehicleResponse>>.Ok(response, "Lấy danh sách xe thành công."));
    }

    /// <summary>
    /// Vehicle details.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<VehicleResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetVehicle([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var result = await _sender.Send(new GetVehicleByIdQuery(userId, id), cancellationToken);

        return Ok(ApiResponse<VehicleResponse>.Ok(VehicleResponse.From(result), "Lấy thông tin xe thành công."));
    }

    /// <summary>
    /// Register a vehicle (cars only). The plate is validated (LC-04) and normalized ("51h 123.45" -> "51H12345").
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<VehicleResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateVehicle([FromBody] CreateVehicleRequest request, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var command = new AddVehicleCommand(
            userId,
            request.LicensePlate ?? string.Empty,
            request.EngineType,
            request.VehicleBrand,
            request.VehicleModel,
            request.CustomName,
            request.VehicleColor,
            request.AutoPayment,
            request.VehicleType);

        var created = await _sender.Send(command, cancellationToken);
        var response = VehicleResponse.From(created);

        return CreatedAtAction(
            nameof(GetVehicle),
            new { id = response.Id },
            ApiResponse<VehicleResponse>.Ok(response, ErrorCodes.MSG_VEHICLE_CREATED_SUCCESS));
    }

    /// <summary>
    /// Full update (the plate may change: format and uniqueness are checked again, the vehicle code follows).
    /// </summary>
    /// <param name="id">Vehicle identifier.</param>
    /// <param name="request">Vehicle details and optional Auto-pay authorization.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated vehicle.</returns>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<VehicleResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateVehicle(
        [FromRoute] Guid id,
        [FromBody] UpdateVehicleRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var command = new EditVehicleCommand(
            userId,
            id,
            request.LicensePlate,
            request.VehicleType,
            request.EngineType,
            request.VehicleBrand,
            request.VehicleModel,
            request.CustomName,
            request.VehicleColor,
            request.AutoPayment,
            request.AutoPaymentPin);

        var updated = await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse<VehicleResponse>.Ok(VehicleResponse.From(updated), ErrorCodes.MSG_VEHICLE_UPDATED_SUCCESS));
    }

    /// <summary>
    /// Delete a vehicle (soft delete; its image is deleted too). Blocked while the vehicle is in use.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> DeleteVehicle([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        await _sender.Send(new RemoveVehicleCommand(userId, id), cancellationToken);

        return Ok(ApiResponse.SuccessResult(ErrorCodes.MSG_VEHICLE_DELETED_SUCCESS));
    }

    /// <summary>
    /// Read a registration certificate (cà-vẹt) image to pre-fill vehicle details.
    /// Multipart field "file", JPG/PNG up to 5MB. The model field holds the Số loại (model code) printed on the card.
    /// Returns 400 when nothing can be read.
    /// </summary>
    /// <param name="request">The uploaded certificate image.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The extracted certificate values.</returns>
    [HttpPost("certificate/ocr")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxCertificateRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxCertificateRequestBytes)]
    [ProducesResponseType(typeof(ApiResponse<CertificateOcrResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ReadCertificate(
        [FromForm] VehicleFileUploadRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var file = request.File;
        if (file == null || file.Length == 0)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_CERTIFICATE_REQUIRED, ErrorCodes.CODE_VALIDATION_FAILED);
        }

        using var memoryStream = new MemoryStream();
        await file.CopyToAsync(memoryStream, cancellationToken);

        var ocrResult = await _sender.Send(
            new OcrCertificateCommand(userId, memoryStream.ToArray(), file.FileName, file.ContentType),
            cancellationToken);

        var response = new CertificateOcrResponse(
            LicensePlate: ocrResult.LicensePlate,
            VehicleBrand: ocrResult.VehicleBrand,
            VehicleModel: ocrResult.VehicleModel,
            VehicleColor: ocrResult.VehicleColor,
            NeedsReview: ocrResult.NeedsReview);

        return Ok(ApiResponse<CertificateOcrResponse>.Ok(response, "Đọc giấy đăng ký xe thành công."));
    }

    /// <summary>
    /// Upload or replace the vehicle image (multipart field "file", JPG/PNG, max 5MB). Stored privately.
    /// </summary>
    [HttpPut("{id:guid}/image")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxImageRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImageRequestBytes)]
    [ProducesResponseType(typeof(ApiResponse<VehicleResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> UploadImage(
        [FromRoute] Guid id,
        [FromForm] VehicleFileUploadRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var content = Array.Empty<byte>();
        if (request.File != null)
        {
            using var memory = new MemoryStream();
            await request.File.CopyToAsync(memory, cancellationToken);
            content = memory.ToArray();
        }

        var result = await _sender.Send(new UploadVehicleImageCommand(userId, id, content), cancellationToken);

        return Ok(ApiResponse<VehicleResponse>.Ok(VehicleResponse.From(result), ErrorCodes.MSG_IMAGE_UPLOADED_SUCCESS));
    }

    /// <summary>
    /// Vehicle image, proxied from private storage (never a public link). Needs the Bearer token.
    /// </summary>
    [HttpGet("{id:guid}/image")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetImage([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var image = await _sender.Send(new GetVehicleImageQuery(userId, id), cancellationToken);

        Response.Headers.CacheControl = "private, no-store";
        return File(image.Content, image.ContentType);
    }

    /// <summary>
    /// Delete the vehicle image.
    /// </summary>
    [HttpDelete("{id:guid}/image")]
    [ProducesResponseType(typeof(ApiResponse<VehicleResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> DeleteImage([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var result = await _sender.Send(new DeleteVehicleImageCommand(userId, id), cancellationToken);

        return Ok(ApiResponse<VehicleResponse>.Ok(VehicleResponse.From(result), "Đã xóa ảnh xe."));
    }

    /// <summary>
    /// Gets all active shares for a vehicle (Owner only, BR-VEH-03).
    /// </summary>
    [HttpGet("{id:guid}/shares")]
    [ProducesResponseType(typeof(ApiResponse<List<VehicleShareResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetVehicleShares([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var result = await _sender.Send(new GetVehicleSharesQuery(id, userId), cancellationToken);
        var response = result.Select(VehicleShareResponse.From).ToList();
        return Ok(ApiResponse<List<VehicleShareResponse>>.Ok(response, "Lấy danh sách chia sẻ xe thành công."));
    }

    /// <summary>
    /// Checks if a recipient email is registered in Identity DB and eligible for vehicle sharing (Owner only, BR-VEH-03).
    /// </summary>
    [HttpGet("{id:guid}/shares/check-recipient")]
    [ProducesResponseType(typeof(ApiResponse<CheckRecipientResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CheckShareRecipient(
        [FromRoute] Guid id,
        [FromQuery] string email,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var result = await _sender.Send(new CheckShareRecipientQuery(id, userId, email), cancellationToken);
        return Ok(ApiResponse<CheckRecipientResponse>.Ok(CheckRecipientResponse.From(result), "Tìm thấy người dùng hợp lệ trong hệ thống."));
    }

    /// <summary>
    /// Shares access to a vehicle with another registered user by email (Owner only, BR-VEH-03).
    /// </summary>
    [HttpPost("{id:guid}/shares")]
    [ProducesResponseType(typeof(ApiResponse<VehicleShareResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ShareVehicle(
        [FromRoute] Guid id,
        [FromBody] ShareVehicleRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        var result = await _sender.Send(new ShareVehicleCommand(
            id,
            userId,
            request.RecipientEmail,
            request.RecipientName), cancellationToken);

        return Ok(ApiResponse<VehicleShareResponse>.Ok(VehicleShareResponse.From(result), "Chia sẻ quyền sử dụng xe thành công."));
    }

    /// <summary>
    /// Revokes shared vehicle access from a user (Owner only, BR-VEH-03).
    /// </summary>
    [HttpDelete("{id:guid}/shares/{shareId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeVehicleShare(
        [FromRoute] Guid id,
        [FromRoute] Guid shareId,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        await _sender.Send(new RevokeVehicleShareCommand(id, shareId, userId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Re-sends the share access notification to the recipient user (Owner only, BR-VEH-03).
    /// </summary>
    [HttpPost("{id:guid}/shares/{shareId:guid}/resend")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResendVehicleShare(
        [FromRoute] Guid id,
        [FromRoute] Guid shareId,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return Unauthenticated();

        await _sender.Send(new ResendVehicleShareCommand(id, shareId, userId), cancellationToken);
        return NoContent();
    }

    // Thrown so the error middleware writes the 401 with an errorCode like every other error
    private static IActionResult Unauthenticated() =>
        throw new UnauthorizedException(VehicleMessages.Unauthenticated);
}
