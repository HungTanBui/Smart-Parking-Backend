using System.Text.Json;
using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using DetailedNotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;
using FaceEnrollmentEntity = SmartParking.Workforce.Domain.Entities.FaceEnrollment;

namespace SmartParking.Workforce.Application.Features.FaceEnrollment;

// ── List (manager reviews the faces of the lot's staff) ─────────────────────────────────────────────────────────

public sealed record GetLotFaceEnrollmentsQuery(Guid LotId, FaceEnrollmentStatus Status)
    : IRequest<IReadOnlyList<ManagerFaceEnrollmentDto>>;

/// <summary>Handles <see cref="GetLotFaceEnrollmentsQuery"/>.</summary>
/// <param name="enrollments">Face enrollment repository.</param>
/// <param name="lots">Gateway to the Parking service (who is on duty at the lot).</param>
/// <param name="directory">Staff names from Identity.</param>
/// <param name="protector">Decrypts the review photos.</param>
public sealed class GetLotFaceEnrollmentsHandler(
    IFaceEnrollmentRepository enrollments,
    IParkingLotGateway lots,
    IStaffDirectory directory,
    IFaceTemplateProtector protector) : IRequestHandler<GetLotFaceEnrollmentsQuery, IReadOnlyList<ManagerFaceEnrollmentDto>>
{
    /// <summary>
    /// Lists the face enrollments in a status of the staff currently on duty at the lot.
    /// </summary>
    /// <param name="request">The lot and the status.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The enrollments, oldest first, with names and (for pending ones) the review photos.</returns>
    public async Task<IReadOnlyList<ManagerFaceEnrollmentDto>> Handle(
        GetLotFaceEnrollmentsQuery request,
        CancellationToken cancellationToken)
    {
        var lotStaff = (await lots.GetActiveAssignmentsByLotIdAsync(request.LotId, cancellationToken))
            .Select(a => a.StaffUserId)
            .Distinct()
            .ToList();
        var rows = await enrollments.GetByStaffIdsAndStatusAsync(lotStaff, request.Status, cancellationToken);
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
    IParkingLotGateway staffAssignments,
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
