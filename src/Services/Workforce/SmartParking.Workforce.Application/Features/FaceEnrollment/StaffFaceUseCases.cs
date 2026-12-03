using System.Text.Json;
using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Interfaces;
using FaceEnrollmentEntity = SmartParking.Workforce.Domain.Entities.FaceEnrollment;

namespace SmartParking.Workforce.Application.Features.FaceEnrollment;

// ── Pose check (guided capture) ─────────────────────────────────────────────────────────────────────────────────

/// <summary>One frame → face found / issue / yaw / frontal, for the capture screen. Nothing is stored.</summary>
public sealed record CheckMyFacePoseQuery(string Image) : IRequest<FacePoseDto>;

public sealed class CheckMyFacePoseValidator : AbstractValidator<CheckMyFacePoseQuery>
{
    public CheckMyFacePoseValidator()
    {
        RuleFor(x => x.Image).NotEmpty().WithMessage(FaceEnrollmentMessages.ImageRequired)
            .Must(FaceImageRules.IsSmallEnough).WithMessage(FaceEnrollmentMessages.ImageTooLarge);
    }
}

public sealed class CheckMyFacePoseHandler(IVisionFaceClient vision) : IRequestHandler<CheckMyFacePoseQuery, FacePoseDto>
{
    public async Task<FacePoseDto> Handle(CheckMyFacePoseQuery request, CancellationToken cancellationToken)
    {
        var pose = await vision.CheckAsync(request.Image, cancellationToken);
        var box = pose.Box is { } b ? new FacePoseBoxDto(b.X, b.Y, b.Width, b.Height) : null;
        return new FacePoseDto(pose.FaceFound, pose.Issue, pose.Yaw, pose.Frontal, box, pose.ImageWidth, pose.ImageHeight);
    }
}

// ── My enrollment status ────────────────────────────────────────────────────────────────────────────────────────

public sealed record GetMyFaceQuery(Guid StaffUserId) : IRequest<FaceEnrollmentInfoDto?>;

public sealed class GetMyFaceHandler(IFaceEnrollmentRepository enrollments)
    : IRequestHandler<GetMyFaceQuery, FaceEnrollmentInfoDto?>
{
    public async Task<FaceEnrollmentInfoDto?> Handle(GetMyFaceQuery request, CancellationToken cancellationToken)
    {
        var latest = await enrollments.GetLatestByStaffAsync(request.StaffUserId, cancellationToken);
        if (latest == null)
        {
            return null;
        }

        var approved = await enrollments.GetLatestApprovedByStaffAsync(request.StaffUserId, cancellationToken);
        return new FaceEnrollmentInfoDto(
            latest.Id,
            latest.Status.ToString(),
            latest.CreatedAt.UtcDateTime,
            latest.ReviewedAt?.UtcDateTime,
            latest.RejectReason,
            approved != null);
    }
}

// ── Enroll ──────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>
/// The staff member enrolls their face: frames taken in one go (look straight, then turn the head), consent given.
/// The new enrollment waits for the lot manager's approval; an earlier approved template stays in use until then.
/// </summary>
public sealed record EnrollMyFaceCommand(Guid StaffUserId, IReadOnlyList<string> Images, string? Challenge, bool Consent)
    : IRequest<FaceEnrollmentInfoDto>;

public sealed class EnrollMyFaceValidator : AbstractValidator<EnrollMyFaceCommand>
{
    public EnrollMyFaceValidator()
    {
        RuleFor(x => x.Images).NotNull().Must(images => images is { Count: >= 2 and <= 6 })
            .WithMessage(FaceEnrollmentMessages.ImagesRequired);
        RuleForEach(x => x.Images).Must(FaceImageRules.IsSmallEnough).WithMessage(FaceEnrollmentMessages.ImageTooLarge);
        RuleFor(x => x.Challenge).Must(FaceImageRules.IsValidChallenge).WithMessage(FaceEnrollmentMessages.ChallengeInvalid);
    }
}

public sealed class EnrollMyFaceHandler(
    IFaceEnrollmentRepository enrollments,
    IParkingLotGateway staffAssignments,
    IVisionFaceClient vision,
    IFaceTemplateProtector protector,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<EnrollMyFaceCommand, FaceEnrollmentInfoDto>
{
    /// <summary>Only the first (frontal) frame is kept, encrypted, for the manager to recognise the person.</summary>
    private const int PhotosKeptForReview = 1;

    public async Task<FaceEnrollmentInfoDto> Handle(EnrollMyFaceCommand request, CancellationToken cancellationToken)
    {
        if (!request.Consent)
        {
            throw new BusinessRuleException(ShiftMessages.FaceConsentRequired, ShiftMessages.FaceConsentRequiredCode);
        }

        if (!protector.IsConfigured)
        {
            throw new FaceServiceUnavailableException(FaceEnrollmentMessages.NotConfigured);
        }

        // A manager has to approve it, so the person must be on duty at a lot.
        if (await staffAssignments.GetActiveByStaffIdAsync(request.StaffUserId, cancellationToken) == null)
        {
            throw new BusinessRuleException(ShiftMessages.StaffNotOnLot, ShiftMessages.StaffNotOnLotCode);
        }

        var result = await vision.EnrollAsync(request.Images, request.Challenge, cancellationToken);
        if (result.Template == null)
        {
            throw new BusinessRuleException(
                result.Message ?? ShiftMessages.FaceServiceUnavailable,
                result.ErrorCode ?? ShiftMessages.FaceServiceUnavailableCode);
        }

        var now = time.GetUtcNow();
        var pending = await enrollments.GetPendingByStaffAsync(request.StaffUserId, cancellationToken);
        pending?.Revoke(now);       // replaced by this one

        var photos = JsonSerializer.Serialize(request.Images.Take(PhotosKeptForReview).ToArray());
        var enrollment = FaceEnrollmentEntity.Create(
            request.StaffUserId,
            protector.Protect(result.Template),
            protector.Protect(photos),
            now,
            now);
        await enrollments.AddAsync(enrollment, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var approved = await enrollments.GetLatestApprovedByStaffAsync(request.StaffUserId, cancellationToken);
        return new FaceEnrollmentInfoDto(
            enrollment.Id, enrollment.Status.ToString(), enrollment.CreatedAt.UtcDateTime, null, null, approved != null);
    }
}

// ── Withdraw consent ────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>The staff member withdraws consent: every active enrollment is revoked and its template deleted.</summary>
public sealed record WithdrawMyFaceCommand(Guid StaffUserId) : IRequest<int>;

public sealed class WithdrawMyFaceHandler(IFaceEnrollmentRepository enrollments, IUnitOfWork unitOfWork, TimeProvider time)
    : IRequestHandler<WithdrawMyFaceCommand, int>
{
    public async Task<int> Handle(WithdrawMyFaceCommand request, CancellationToken cancellationToken)
    {
        var active = await enrollments.GetActiveByStaffAsync(request.StaffUserId, cancellationToken);
        var now = time.GetUtcNow();
        foreach (var enrollment in active)
        {
            enrollment.Revoke(now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return active.Count;
    }
}
