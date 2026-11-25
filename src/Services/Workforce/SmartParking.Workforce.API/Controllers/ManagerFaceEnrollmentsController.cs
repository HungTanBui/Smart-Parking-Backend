using SmartParking.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Workforce.API.Authorization;
using SmartParking.Workforce.API.Controllers.Base;
using SmartParking.Workforce.API.DTOs;
using SmartParking.Workforce.Application.Common.Models;
using SmartParking.Workforce.Application.Features.FaceEnrollment;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.API.Controllers;

/// <summary>
/// The lot manager reviews the face enrollments of the staff on duty at the lot: the AI only knows the frames show
/// one real person, the manager confirms it is that staff member. Another manager's lot answers 404.
/// </summary>
[ApiController]
[Route("api/v1/manager/parking-lots/{lotId:guid}/face-enrollments")]
[Authorize(Policy = AuthorizationPolicies.ManagerOnly)]
[ServiceFilter(typeof(ManagedLotAccessFilter))]
public sealed class ManagerFaceEnrollmentsController : ApiControllerBase
{
    /// <summary>Đăng ký khuôn mặt của nhân viên trong bãi (mặc định: đang chờ duyệt), kèm ảnh lúc đăng ký.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ManagerFaceEnrollmentDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetEnrollments(
        Guid lotId,
        [FromQuery] FaceEnrollmentStatus status = FaceEnrollmentStatus.PendingApproval,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = Paging.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var data = await Sender.Send(new GetLotFaceEnrollmentsQuery(lotId, status), cancellationToken);
        return Ok(ApiResponse<PagedResult<ManagerFaceEnrollmentDto>>.Ok(Paging.Of(data, page, pageSize)));
    }

    /// <summary>Duyệt: mẫu này thay mẫu cũ để chấm công; ảnh đăng ký bị xoá.</summary>
    [HttpPost("{enrollmentId:guid}/approve")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Approve(Guid lotId, Guid enrollmentId, CancellationToken cancellationToken)
    {
        await Sender.Send(new ApproveFaceEnrollmentCommand(lotId, enrollmentId, GetUserId()), cancellationToken);
        return Ok(ApiResponse.SuccessResult(ShiftMessages.FaceEnrollmentApproved));
    }

    /// <summary>Từ chối (bắt buộc lý do); ảnh đăng ký bị xoá.</summary>
    [HttpPost("{enrollmentId:guid}/reject")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reject(
        Guid lotId,
        Guid enrollmentId,
        [FromBody] RejectFaceEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        await Sender.Send(new RejectFaceEnrollmentCommand(lotId, enrollmentId, GetUserId(), request.Reason), cancellationToken);
        return Ok(ApiResponse.SuccessResult(ShiftMessages.FaceEnrollmentRejected));
    }
}
