namespace SmartParking.Parking.Domain.Entities;

/// <summary>
/// Evidence that a customer accepted one parking policy version. Only the user, the version and the time are kept
/// (no IP address), to hold as little personal data as possible (Decree 13/2023).
/// </summary>
public class ParkingPolicyAcceptance
{
    public Guid Id { get; private set; }

    /// <summary>Identity user id (JWT <c>sub</c>).</summary>
    public Guid UserId { get; private set; }

    public Guid PolicyVersionId { get; private set; }

    public DateTime AcceptedAtUtc { get; private set; }

    /// <summary>SHA-256 (hex) of the accepted version's content at acceptance time, copied from the version.</summary>
    public string ContentHash { get; private set; } = string.Empty;

    public ParkingPolicyVersion PolicyVersion { get; private set; } = null!;

    /// <summary>
    /// Used by EF Core to materialize rows.
    /// </summary>
    private ParkingPolicyAcceptance() { }

    /// <summary>
    /// Records that the user accepted the policy version.
    /// </summary>
    /// <param name="userId">Customer who accepted.</param>
    /// <param name="version">Accepted version; its id and content hash are recorded.</param>
    /// <param name="nowUtc">Current UTC time.</param>
    /// <returns>The new acceptance.</returns>
    public static ParkingPolicyAcceptance Create(Guid userId, ParkingPolicyVersion version, DateTime nowUtc) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        PolicyVersionId = version.Id,
        ContentHash = version.ContentHash,
        AcceptedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)
    };
}
