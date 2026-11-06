using System.Text.Json;
using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using DetailedNotFoundException = SmartParking.Parking.Application.Common.Models.Exceptions.NotFoundException;
using FaceEnrollmentEntity = SmartParking.Parking.Domain.Entities.FaceEnrollment;

namespace SmartParking.Parking.Application.Features.FaceEnrollment;

// ── List (manager reviews the faces of the lot's staff) ─────────────────────────────────────────────────────────

public sealed record GetLotFaceEnrollmentsQuery(Guid LotId, FaceEnrollmentStatus Status)
    : IRequest<IReadOnlyList<ManagerFaceEnrollmentDto>>;

public sealed class GetLotFaceEnrollmentsHandler(
    IFaceEnrollmentRepository enrollments,
    IStaffDirectory directory,
    IFaceTemplateProtector protector) : IRequestHandler<GetLotFaceEnrollmentsQuery, IReadOnlyList<ManagerFaceEnrollmentDto>>
{
    public async Task<IReadOnlyList<ManagerFaceEnrollmentDto>> Handle(
        GetLotFaceEnrollmentsQuery request,
        CancellationToken cancellationToken)
    {
        var rows = await enrollments.GetByLotStaffAndStatusAsync(request.LotId, request.Status, cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var names = await directory.GetByIdsAsync(rows.Select(x => x.StaffUserId).Distinct().ToList(), cancellationToken);
        return rows.Select(x => new ManagerFaceEnrollmentDto(
                x.Id,
                x.StaffUserId,
                names.Found.TryGetValue(x.StaffUserId, out var person) ? person.FullName : null,
                x.Status.ToString(),
                x.CreatedAt.UtcDateTime,
                x.ConsentAt.UtcDateTime,
                Photos(x)))
            .ToList();
    }

    private IReadOnlyList<string> Photos(FaceEnrollmentEntity enrollment)
    {
        if (enrollment.EncryptedPhotos == null || protector.Unprotect(enrollment.EncryptedPhotos) is not { } json)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

// ── Approve / reject ────────────────────────────────────────────────────────────────────────────────────────────

public sealed record ApproveFaceEnrollmentCommand(Guid LotId, Guid EnrollmentId, Guid ManagerId) : IRequest<Unit>;

public sealed record RejectFaceEnrollmentCommand(Guid LotId, Guid EnrollmentId, Guid ManagerId, string Reason) : IRequest<Unit>;

public sealed class RejectFaceEnrollmentValidator : AbstractValidator<RejectFaceEnrollmentCommand>
{
    public RejectFaceEnrollmentValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500).WithMessage(FaceEnrollmentMessages.RejectReasonRequired);
    }
}

public sealed class ReviewFaceEnrollmentHandler(
    IFaceEnrollmentRepository enrollments,
    IStaffAssignmentRepository staffAssignments,
    IUnitOfWork unitOfWork,
    TimeProvider time) :
    IRequestHandler<ApproveFaceEnrollmentCommand, Unit>,
    IRequestHandler<RejectFaceEnrollmentCommand, Unit>
{
    /// <summary>Approving replaces (revokes) the person's previous approved template and deletes the review photo.</summary>
    public async Task<Unit> Handle(ApproveFaceEnrollmentCommand request, CancellationToken cancellationToken)
    {
        var enrollment = await LoadPendingAsync(request.LotId, request.EnrollmentId, cancellationToken);
        var now = time.GetUtcNow();
        var previous = await enrollments.GetLatestApprovedByStaffAsync(enrollment.StaffUserId, cancellationToken);
        previous?.Revoke(now);
        enrollment.Approve(request.ManagerId, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }

    public async Task<Unit> Handle(RejectFaceEnrollmentCommand request, CancellationToken cancellationToken)
    {
        var enrollment = await LoadPendingAsync(request.LotId, request.EnrollmentId, cancellationToken);
        enrollment.Reject(request.ManagerId, time.GetUtcNow(), request.Reason);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }

    /// <summary>Only enrollments of staff on duty at this lot; anything else looks like it does not exist.</summary>
    private async Task<FaceEnrollmentEntity> LoadPendingAsync(Guid lotId, Guid enrollmentId, CancellationToken ct)
    {
        var enrollment = await enrollments.GetByIdAsync(enrollmentId, ct);
        var onLot = enrollment != null &&
                    (await staffAssignments.GetActiveAssignmentsByLotIdAsync(lotId, ct))
                    .Any(x => x.StaffUserId == enrollment.StaffUserId);
        if (enrollment == null || !onLot)
        {
            throw new DetailedNotFoundException(
                FaceEnrollmentMessages.EnrollmentNotFoundCode, "enrollmentId", FaceEnrollmentMessages.EnrollmentNotFound);
        }

        if (enrollment.Status != FaceEnrollmentStatus.PendingApproval)
        {
            throw new BusinessRuleException(FaceEnrollmentMessages.AlreadyReviewed, FaceEnrollmentMessages.AlreadyReviewedCode);
        }

        return enrollment;
    }
}
