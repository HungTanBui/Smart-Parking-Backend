using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Vehicle.API.DTOs;
using SmartParking.Vehicle.API.Extensions;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.OcrCertificate;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.RemoveVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetMyVehicles;

using SmartParking.Vehicle.API.Controllers.Base;

namespace SmartParking.Vehicle.API.Controllers;

[ApiController]
[Route("api/user/vehicle")]
[Authorize]
public class VehicleController : ApiControllerBase
{
    private readonly ISender _sender;

    public VehicleController(ISender sender) : base(sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// 1. Get All Vehicles tied to the authenticated user.
    /// </summary>
    [HttpGet("my-vehicles")]
    [ProducesResponseType(typeof(List<VehicleDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyVehicles([FromQuery] bool? wrap, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return Unauthorized(ApiResponse.Fail("User is not authenticated.", 401));
        }

        var result = await _sender.Send(new GetMyVehiclesQuery(userId.Value), cancellationToken);

        if (wrap == true || Request.Query.ContainsKey("wrap"))
        {
            return Ok(new
            {
                status = 200,
                success = true,
                data = result,
                vehicles = result
            });
        }

        return Ok(result);
    }

    /// <summary>
    /// 2. Modify Vehicle Information (customName, vehicleColor, engineType).
    /// </summary>
    [HttpPost("edit/{vehicleid}")]
    [ProducesResponseType(typeof(EditVehicleResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> EditVehicle(
        [FromRoute] string vehicleid,
        [FromBody] EditVehicleRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return Unauthorized(ApiResponse.Fail("User is not authenticated.", 401));
        }

        var command = new EditVehicleCommand(
            userId.Value,
            vehicleid,
            request.CustomName,
            request.VehicleColor,
            request.EngineType);

        var updated = await _sender.Send(command, cancellationToken);

        var response = new EditVehicleResponse(
            Status: 200,
            Success: true,
            VehicleId: updated.VehicleId,
            LicensePlate: updated.LicensePlate,
            EngineType: updated.EngineType,
            VehicleBrand: updated.VehicleBrand,
            VehicleModel: updated.VehicleModel,
            CustomName: updated.CustomName,
            VehicleColor: updated.VehicleColor
        );

        return Ok(response);
    }

    /// <summary>
    /// 3. Remove / Unregister a vehicle from the user's account.
    /// </summary>
    [HttpPost("remove/{vehicleid}")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveVehicle(
        [FromRoute] string vehicleid,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return Unauthorized(ApiResponse.Fail("User is not authenticated.", 401));
        }

        await _sender.Send(new RemoveVehicleCommand(userId.Value, vehicleid), cancellationToken);

        return Ok(new ApiResponse
        {
            Status = 200,
            Success = true,
            Message = "Vehicle removed successfully"
        });
    }

    /// <summary>
    /// 4. Register / Add New Vehicle.
    /// </summary>
    [HttpPost("add-vehicle")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> AddVehicle(
        [FromBody] AddVehicleRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return Unauthorized(ApiResponse.Fail("User is not authenticated.", 401));
        }

        var command = new AddVehicleCommand(
            userId.Value,
            request.LicensePlate,
            request.EngineType,
            request.VehicleBrand,
            request.VehicleModel,
            request.CustomName,
            request.VehicleColor,
            request.AutoPayment
        );

        await _sender.Send(command, cancellationToken);

        return Ok(new ApiResponse
        {
            Status = 200,
            Success = true,
            Message = "Thêm phương tiện thành công!"
        });
    }

    /// <summary>
    /// 5. Upload Registration Certificate (cà-vẹt) to auto-fill vehicle details using OCR.
    /// </summary>
    [HttpPost("add-vehicle-certificate")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(CertificateOcrResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> UploadCertificate(
        [FromForm] UploadCertificateRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        if (!userId.HasValue)
        {
            return Unauthorized(ApiResponse.Fail("User is not authenticated.", 401));
        }

        var file = request?.Certificate ?? Request.Form.Files.FirstOrDefault();
        if (file == null || file.Length == 0)
        {
            return BadRequest(ApiResponse.Fail("Tệp ảnh giấy đăng ký xe (certificate) không được để trống.", 400));
        }

        using var memoryStream = new MemoryStream();
        await file.CopyToAsync(memoryStream, cancellationToken);
        var bytes = memoryStream.ToArray();

        var command = new OcrCertificateCommand(
            userId.Value,
            bytes,
            file.FileName,
            file.ContentType
        );

        var ocrResult = await _sender.Send(command, cancellationToken);

        var response = new CertificateOcrResponse(
            Status: 200,
            LicensePlate: ocrResult.LicensePlate,
            VehicleBrand: ocrResult.VehicleBrand,
            VehicleModel: ocrResult.VehicleModel,
            VehicleColor: ocrResult.VehicleColor
        );

        return Ok(response);
    }
}
