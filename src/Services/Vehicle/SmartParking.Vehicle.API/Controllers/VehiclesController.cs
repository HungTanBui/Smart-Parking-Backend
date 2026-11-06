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
            ApiResponse<VehicleResponse>.Ok(response, "Thêm phương tiện thành công!"));
    }

    /// <summary>
    /// Full update (the plate may change: format and uniqueness are checked again, the vehicle code follows).
    /// </summary>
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
            request.AutoPayment);

        var updated = await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse<VehicleResponse>.Ok(VehicleResponse.From(updated), "Cập nhật xe thành công."));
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

        return Ok(ApiResponse.SuccessResult("Đã xóa xe."));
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
            throw new BusinessRuleException(VehicleMessages.CertificateRequired, CommonErrorCodes.ValidationError);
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

        return Ok(ApiResponse<VehicleResponse>.Ok(VehicleResponse.From(result), "Cập nhật ảnh xe thành công."));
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

    // Thrown so the error middleware writes the 401 with an errorCode like every other error
    private static IActionResult Unauthenticated() =>
        throw new UnauthorizedException(VehicleMessages.Unauthenticated);
}
