using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Interfaces;

public interface IFaceEnrollmentRepository
{
    /// <summary>Gets a face enrollment by identifier.</summary>
    /// <param name="id">The enrollment identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The enrollment when found; otherwise null.</returns>
    Task<FaceEnrollment?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Gets the latest enrollment for a staff user.</summary>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The latest enrollment when found; otherwise null.</returns>
    Task<FaceEnrollment?> GetLatestByStaffAsync(Guid staffUserId, CancellationToken ct = default);

    /// <summary>Gets the latest approved enrollment for a staff user.</summary>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The approved enrollment when found; otherwise null.</returns>
    Task<FaceEnrollment?> GetLatestApprovedByStaffAsync(Guid staffUserId, CancellationToken ct = default);

    /// <summary>Gets a pending enrollment for a staff user.</summary>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The pending enrollment when found; otherwise null.</returns>
    Task<FaceEnrollment?> GetPendingByStaffAsync(Guid staffUserId, CancellationToken ct = default);

    /// <summary>Gets enrollments for the supplied lot staff and status.</summary>
    /// <param name="staffUserIds">The identifiers of staff assigned to the lot.</param>
    /// <param name="status">The enrollment status.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching enrollments.</returns>
    Task<IReadOnlyList<FaceEnrollment>> GetByStaffIdsAndStatusAsync(IReadOnlyCollection<Guid> staffUserIds, FaceEnrollmentStatus status, CancellationToken ct = default);

    /// <summary>Gets enrollments for active staff of a parking lot and status.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="status">The enrollment status.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching enrollments.</returns>
    Task<IReadOnlyList<FaceEnrollment>> GetByLotStaffAndStatusAsync(Guid parkingLotId, FaceEnrollmentStatus status, CancellationToken ct = default);

    /// <summary>Adds a face enrollment to the current unit of work.</summary>
    /// <param name="enrollment">The enrollment to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    /// <summary>Approved and pending-approval enrollments of the staff member (withdrawal revokes them all).</summary>
    Task<IReadOnlyList<FaceEnrollment>> GetActiveByStaffAsync(Guid staffUserId, CancellationToken ct = default);

    Task AddAsync(FaceEnrollment enrollment, CancellationToken ct = default);
}
