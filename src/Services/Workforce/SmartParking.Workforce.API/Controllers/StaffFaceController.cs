using SmartParking.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Workforce.API.Controllers.Base;
using SmartParking.Workforce.API.DTOs;
using SmartParking.Workforce.Application.Features.FaceEnrollment;
using SmartParking.Workforce.Application.Features.Shifts;

namespace SmartParking.Workforce.API.Controllers;

/// <summary>
/// Staff side of face attendance: pose check for the guided capture, own enrollment status, enroll (with consent,
/// approved later by the lot manager) and withdraw consent. Frames and templates are never logged.
/// </summary>
[ApiController]
[Route("api/v1/staff/face")]
[Authorize(Roles = "Staff")]
public sealed class StaffFaceController : ApiControllerBase
{
    /// <summary>Kiểm tra tư thế một khung hình (app gọi vài lần mỗi giây khi chụp có hướng dẫn). Không lưu gì.</summary>
    [HttpPost("check")]
    [ProducesResponseType(typeof(ApiResponse<FacePoseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> CheckPose([FromBody] FacePoseCheckRequest request, CancellationToken cancellationToken)
    {
        var data = await Sender.Send(new CheckMyFacePoseQuery(request.Image), cancellationToken);
        return Ok(ApiResponse<FacePoseDto>.Ok(data, FaceEnrollmentMessages.PoseChecked));
    }

    /// <summary>Trạng thái đăng ký khuôn mặt của tôi (null khi chưa đăng ký).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<FaceEnrollmentInfoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        var data = await Sender.Send(new GetMyFaceQuery(GetUserId()), cancellationToken);
        return Ok(ApiResponse<FaceEnrollmentInfoDto?>.Ok(data));
    }

    /// <summary>Đăng ký khuôn mặt (cần đồng ý xử lý dữ liệu sinh trắc học); chờ quản lý bãi duyệt.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<FaceEnrollmentInfoDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Enroll([FromBody] EnrollFaceRequest request, CancellationToken cancellationToken)
    {
        var data = await Sender.Send(
            new EnrollMyFaceCommand(GetUserId(), request.Images, request.Challenge, request.Consent), cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<FaceEnrollmentInfoDto>.Ok(data, ShiftMessages.FaceEnrollmentSubmitted));
    }

    /// <summary>Rút lại đồng ý: thu hồi và xoá mẫu khuôn mặt của tôi.</summary>
    [HttpDelete]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Withdraw(CancellationToken cancellationToken)
    {
        await Sender.Send(new WithdrawMyFaceCommand(GetUserId()), cancellationToken);
        return Ok(ApiResponse.SuccessResult(ShiftMessages.FaceEnrollmentRevoked));
    }
}
