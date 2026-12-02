using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Entities;

public class FaceEnrollment
{
    public Guid Id { get; private set; }
    public Guid StaffUserId { get; private set; }
    public string? EncryptedTemplate { get; private set; }
    public FaceEnrollmentStatus Status { get; private set; }
    public DateTimeOffset ConsentAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? RejectReason { get; private set; }
    public string? EncryptedPhotos { get; private set; }

    private FaceEnrollment()
    {
    }

    /// <summary>
    /// Creates a face enrollment awaiting manager approval.
    /// </summary>
    /// <param name="staffUserId">The enrolled staff user identifier.</param>
    /// <param name="encryptedTemplate">The encrypted face template.</param>
    /// <param name="encryptedPhotos">The optional encrypted review photos.</param>
    /// <param name="consentAt">The UTC consent timestamp.</param>
    /// <param name="createdAt">The UTC creation timestamp.</param>
    /// <returns>A pending face enrollment.</returns>
    public static FaceEnrollment Create(
        Guid staffUserId,
        string encryptedTemplate,
        string? encryptedPhotos,
        DateTimeOffset consentAt,
        DateTimeOffset createdAt)
    {
        if (staffUserId == Guid.Empty)
        {
            throw new ArgumentException("Staff user ID is required.", nameof(staffUserId));
        }

        if (string.IsNullOrWhiteSpace(encryptedTemplate))
        {
            throw new ArgumentException("Encrypted face template is required.", nameof(encryptedTemplate));
        }

        return new FaceEnrollment
        {
            Id = Guid.NewGuid(),
            StaffUserId = staffUserId,
            EncryptedTemplate = encryptedTemplate,
            EncryptedPhotos = string.IsNullOrWhiteSpace(encryptedPhotos) ? null : encryptedPhotos,
            Status = FaceEnrollmentStatus.PendingApproval,
            ConsentAt = consentAt.ToUniversalTime(),
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    /// <summary>
    /// Approves the enrollment while retaining its encrypted photo so the lot manager can review the registered face in staff details.
    /// </summary>
    /// <param name="by">The reviewer identifier.</param>
    /// <param name="at">The UTC review timestamp.</param>
    public void Approve(Guid by, DateTimeOffset at)
    {
        SetReview(FaceEnrollmentStatus.Approved, by, at, null);
    }

    /// <summary>
    /// Rejects the enrollment and removes temporary review photos.
    /// </summary>
    /// <param name="by">The reviewer identifier.</param>
    /// <param name="at">The UTC review timestamp.</param>
    /// <param name="reason">The rejection reason.</param>
    public void Reject(Guid by, DateTimeOffset at, string reason)
    {
        var trimmedReason = reason?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedReason) || trimmedReason.Length > 500)
        {
            throw new ArgumentException("Reject reason must contain between 1 and 500 characters.", nameof(reason));
        }

        SetReview(FaceEnrollmentStatus.Rejected, by, at, trimmedReason);
        ClearPhotos();
    }

    /// <summary>
    /// Revokes consent and deletes all stored biometric material.
    /// </summary>
    /// <param name="at">The UTC revocation timestamp.</param>
    public void Revoke(DateTimeOffset at)
    {
        Status = FaceEnrollmentStatus.Revoked;
        ReviewedAt = at.ToUniversalTime();
        EncryptedTemplate = null;
        ClearPhotos();
    }

    /// <summary>
    /// Deletes the temporary encrypted enrollment photos.
    /// </summary>
    public void ClearPhotos()
    {
        EncryptedPhotos = null;
    }

    /// <summary>
    /// Applies common face enrollment review metadata.
    /// </summary>
    /// <param name="status">The terminal review status.</param>
    /// <param name="by">The reviewer identifier.</param>
    /// <param name="at">The UTC review timestamp.</param>
    /// <param name="rejectReason">The optional rejection reason.</param>
    private void SetReview(FaceEnrollmentStatus status, Guid by, DateTimeOffset at, string? rejectReason)
    {
        if (by == Guid.Empty)
        {
            throw new ArgumentException("Reviewer ID is required.", nameof(by));
        }

        Status = status;
        ReviewedBy = by;
        ReviewedAt = at.ToUniversalTime();
        RejectReason = rejectReason;
    }
}
