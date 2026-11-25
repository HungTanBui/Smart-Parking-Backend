using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>
/// One row of a lot's policy history, projected in the database: no clause text is loaded, only the counts.
/// </summary>
/// <param name="Id">Version id.</param>
/// <param name="VersionNumber">Version number within the lot.</param>
/// <param name="Title">Policy title.</param>
/// <param name="Status">Published or Superseded (never Draft).</param>
/// <param name="PublishedAtUtc">When the version was put in force (UTC).</param>
/// <param name="UpdatedAtUtc">Last change (UTC); for a superseded version, the moment it was superseded.</param>
/// <param name="ClauseCount">Number of clauses in the version.</param>
/// <param name="AcceptanceCount">Number of acceptances recorded for this exact version.</param>
public sealed record PolicyHistoryEntry(
    Guid Id,
    int VersionNumber,
    string Title,
    ParkingPolicyStatus Status,
    DateTime PublishedAtUtc,
    DateTime UpdatedAtUtc,
    int ClauseCount,
    int AcceptanceCount);
