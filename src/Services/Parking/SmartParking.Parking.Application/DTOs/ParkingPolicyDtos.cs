namespace SmartParking.Parking.Application.DTOs;

/// <summary>One clause: plain text where only <c>**bold**</c> and line breaks carry meaning.</summary>
/// <param name="Title">Clause heading.</param>
/// <param name="Body">Clause content.</param>
public sealed record PolicyClauseDto(string Title, string Body);

/// <summary>A published policy version (or the SPACEIN default when <see cref="IsDefault"/>).</summary>
/// <param name="PolicyVersionId">Version id; the customer sends it back when accepting.</param>
/// <param name="LotId">Lot the version belongs to; null = SPACEIN default.</param>
/// <param name="IsDefault">True for the SPACEIN default policy.</param>
/// <param name="VersionNumber">Version number within the lot.</param>
/// <param name="Title">Policy title.</param>
/// <param name="Clauses">Clauses in display order.</param>
/// <param name="PublishedAt">Publication time (UTC); null for a draft.</param>
public sealed record LotPolicyDto(
    Guid PolicyVersionId,
    Guid? LotId,
    bool IsDefault,
    int VersionNumber,
    string Title,
    IReadOnlyList<PolicyClauseDto> Clauses,
    DateTime? PublishedAt);

/// <summary>The policy in force at a lot, plus whether the signed-in customer has accepted that version.</summary>
/// <param name="PolicyVersionId">Version id in force.</param>
/// <param name="LotId">Lot the version belongs to; null = SPACEIN default.</param>
/// <param name="IsDefault">True when the lot uses the SPACEIN default.</param>
/// <param name="VersionNumber">Version number.</param>
/// <param name="Title">Policy title.</param>
/// <param name="Clauses">Clauses in display order.</param>
/// <param name="PublishedAt">Publication time (UTC).</param>
/// <param name="Accepted">The customer accepted this exact version.</param>
/// <param name="AcceptedAt">When they accepted it (UTC); null when not accepted.</param>
public sealed record CustomerLotPolicyDto(
    Guid PolicyVersionId,
    Guid? LotId,
    bool IsDefault,
    int VersionNumber,
    string Title,
    IReadOnlyList<PolicyClauseDto> Clauses,
    DateTime? PublishedAt,
    bool Accepted,
    DateTime? AcceptedAt);

/// <summary>The lot's draft (never published yet, so <see cref="PublishedAt"/> is always null).</summary>
/// <param name="PolicyVersionId">Draft id.</param>
/// <param name="LotId">Lot the draft belongs to.</param>
/// <param name="IsDefault">Always false for a lot draft.</param>
/// <param name="VersionNumber">Number the draft will get when published.</param>
/// <param name="Title">Policy title.</param>
/// <param name="Clauses">Clauses in display order.</param>
/// <param name="PublishedAt">Always null.</param>
/// <param name="UpdatedAt">Last save of the draft (UTC).</param>
public sealed record DraftLotPolicyDto(
    Guid PolicyVersionId,
    Guid? LotId,
    bool IsDefault,
    int VersionNumber,
    string Title,
    IReadOnlyList<PolicyClauseDto> Clauses,
    DateTime? PublishedAt,
    DateTime UpdatedAt);

/// <summary>What the lot's manager edits: the lot's own published version, its draft and the SPACEIN default.</summary>
/// <param name="Published">The lot's own version in force; null = the lot uses the default.</param>
/// <param name="Draft">The lot's draft; null when none.</param>
/// <param name="DefaultPolicy">The SPACEIN default in force.</param>
public sealed record ManagerLotPolicyDto(
    LotPolicyDto? Published,
    DraftLotPolicyDto? Draft,
    LotPolicyDto DefaultPolicy);

/// <summary>Result of accepting a policy version.</summary>
/// <param name="PolicyVersionId">Accepted version.</param>
/// <param name="Accepted">Always true.</param>
/// <param name="AcceptedAt">Time of the first acceptance of this version (UTC).</param>
public sealed record PolicyAcceptanceDto(Guid PolicyVersionId, bool Accepted, DateTime AcceptedAt);

/// <summary>One entry of a lot's policy history: a version of its own that was published at some point.</summary>
/// <param name="PolicyVersionId">Version id.</param>
/// <param name="VersionNumber">Version number within the lot.</param>
/// <param name="Title">Policy title.</param>
/// <param name="Status"><c>Published</c> (in force) or <c>Superseded</c>.</param>
/// <param name="PublishedAt">Publication time (UTC).</param>
/// <param name="SupersededAt">When the version was taken out of force (UTC); null while it is in force.</param>
/// <param name="ClauseCount">Number of clauses.</param>
/// <param name="AcceptanceCount">Number of customers who accepted this exact version.</param>
public sealed record PolicyHistoryItemDto(
    Guid PolicyVersionId,
    int VersionNumber,
    string Title,
    string Status,
    DateTime PublishedAt,
    DateTime? SupersededAt,
    int ClauseCount,
    int AcceptanceCount);

/// <summary>Full content of one of a lot's published or superseded versions.</summary>
/// <param name="PolicyVersionId">Version id.</param>
/// <param name="LotId">Lot the version belongs to.</param>
/// <param name="IsDefault">Always false (the SPACEIN default is not part of a lot's history).</param>
/// <param name="VersionNumber">Version number within the lot.</param>
/// <param name="Title">Policy title.</param>
/// <param name="Clauses">Clauses in display order.</param>
/// <param name="PublishedAt">Publication time (UTC).</param>
/// <param name="Status"><c>Published</c> (in force) or <c>Superseded</c>.</param>
/// <param name="SupersededAt">When the version was taken out of force (UTC); null while it is in force.</param>
/// <param name="AcceptanceCount">Number of customers who accepted this exact version.</param>
/// <param name="ContentHash">Lower-case hex SHA-256 of the title and clauses.</param>
public sealed record PolicyVersionDetailDto(
    Guid PolicyVersionId,
    Guid? LotId,
    bool IsDefault,
    int VersionNumber,
    string Title,
    IReadOnlyList<PolicyClauseDto> Clauses,
    DateTime? PublishedAt,
    string Status,
    DateTime? SupersededAt,
    int AcceptanceCount,
    string ContentHash);
