namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

/// <summary>
/// Column shape of the raw history query in <see cref="ParkingPolicyRepository"/>. Property names must match the
/// SELECT aliases; <see cref="Status"/> is the stored tinyint.
/// </summary>
internal sealed class PolicyHistoryRow
{
    public Guid Id { get; set; }

    public int VersionNumber { get; set; }

    public string Title { get; set; } = string.Empty;

    public byte Status { get; set; }

    public DateTime? PublishedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public int ClauseCount { get; set; }

    public int AcceptanceCount { get; set; }
}
