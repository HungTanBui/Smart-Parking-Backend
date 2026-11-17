using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Domain.Entities;

/// <summary>
/// One version of a lot's parking policy (rules the customer agrees to before the first booking at the lot).
/// <see cref="ParkingLotId"/> null is the SPACEIN default used by every lot without a policy of its own.
/// A published version is never edited: a customer's acceptance must keep pointing at the exact text they read,
/// so a change is a new version and the old one becomes <see cref="ParkingPolicyStatus.Superseded"/>.
/// </summary>
public class ParkingPolicyVersion
{
    private static readonly JsonSerializerOptions ContentJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Keep Vietnamese readable in the stored JSON; the text is never rendered as HTML
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public Guid Id { get; private set; }

    /// <summary>Lot the version belongs to; null = SPACEIN default policy.</summary>
    public Guid? ParkingLotId { get; private set; }

    /// <summary>Increases per lot (the default policy has its own sequence).</summary>
    public int VersionNumber { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Clauses as JSON: <c>[{ "title": "...", "body": "..." }]</c>.</summary>
    public string ClausesJson { get; private set; } = "[]";

    /// <summary>Lower-case hex SHA-256 of the title and clauses: proves which text an acceptance refers to.</summary>
    public string ContentHash { get; private set; } = string.Empty;

    public ParkingPolicyStatus Status { get; private set; }

    public DateTime? PublishedAtUtc { get; private set; }

    /// <summary>Manager or admin who published the version; null for the seeded default.</summary>
    public Guid? PublishedBy { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    /// <summary>
    /// Used by EF Core to materialize rows.
    /// </summary>
    private ParkingPolicyVersion() { }

    /// <summary>
    /// Starts a new draft for a lot (or for the default policy when <paramref name="parkingLotId"/> is null).
    /// </summary>
    /// <param name="parkingLotId">Lot the draft belongs to; null = SPACEIN default.</param>
    /// <param name="versionNumber">Number the version will most likely get once published.</param>
    /// <param name="title">Policy title (already trimmed and validated).</param>
    /// <param name="clauses">Clauses (already trimmed and validated).</param>
    /// <param name="nowUtc">Current UTC time.</param>
    /// <returns>The new draft.</returns>
    public static ParkingPolicyVersion CreateDraft(Guid? parkingLotId, int versionNumber, string title, IReadOnlyList<PolicyClause> clauses, DateTime nowUtc)
    {
        var now = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        var version = new ParkingPolicyVersion
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            VersionNumber = versionNumber,
            Status = ParkingPolicyStatus.Draft,
            CreatedAtUtc = now
        };
        version.SetContent(title, clauses, now);
        return version;
    }

    /// <summary>
    /// Replaces the content of the draft.
    /// </summary>
    /// <param name="title">Policy title (already trimmed and validated).</param>
    /// <param name="clauses">Clauses (already trimmed and validated).</param>
    /// <param name="nowUtc">Current UTC time.</param>
    /// <exception cref="InvalidOperationException">The version is not a draft.</exception>
    public void UpdateDraft(string title, IReadOnlyList<PolicyClause> clauses, DateTime nowUtc)
    {
        EnsureStatus(ParkingPolicyStatus.Draft);
        SetContent(title, clauses, DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    /// <summary>
    /// Puts the draft in force.
    /// </summary>
    /// <param name="versionNumber">Final version number (latest of the lot + 1).</param>
    /// <param name="publishedBy">Manager or admin who publishes.</param>
    /// <param name="nowUtc">Current UTC time.</param>
    /// <exception cref="InvalidOperationException">The version is not a draft.</exception>
    public void Publish(int versionNumber, Guid publishedBy, DateTime nowUtc)
    {
        EnsureStatus(ParkingPolicyStatus.Draft);
        var now = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        VersionNumber = versionNumber;
        Status = ParkingPolicyStatus.Published;
        PublishedAtUtc = now;
        PublishedBy = publishedBy;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Takes the published version out of force (a newer version was published, or the lot went back to the default).
    /// </summary>
    /// <param name="nowUtc">Current UTC time.</param>
    /// <exception cref="InvalidOperationException">The version is not published.</exception>
    public void Supersede(DateTime nowUtc)
    {
        EnsureStatus(ParkingPolicyStatus.Published);
        Status = ParkingPolicyStatus.Superseded;
        // Invariant: a Superseded version is final and must never be modified again. Its UpdatedAtUtc is therefore
        // the moment it was superseded, and the policy history/version APIs return it as "supersededAt".
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Reads the stored clauses.
    /// </summary>
    /// <returns>The clauses in display order.</returns>
    public IReadOnlyList<PolicyClause> GetClauses() =>
        JsonSerializer.Deserialize<List<PolicyClause>>(ClausesJson, ContentJson) ?? [];

    /// <summary>
    /// Serializes clauses the way they are stored in <see cref="ClausesJson"/>.
    /// </summary>
    /// <param name="clauses">Clauses to serialize.</param>
    /// <returns>The JSON array.</returns>
    public static string SerializeClauses(IReadOnlyList<PolicyClause> clauses) =>
        JsonSerializer.Serialize(clauses, ContentJson);

    /// <summary>
    /// Hash of a policy's content, stable for the same title and clauses.
    /// </summary>
    /// <param name="title">Policy title.</param>
    /// <param name="clausesJson">Clauses as stored (see <see cref="SerializeClauses"/>).</param>
    /// <returns>Lower-case hex SHA-256 (64 characters).</returns>
    public static string ComputeContentHash(string title, string clausesJson)
    {
        // The title is JSON-encoded too, so no separator choice can make two different contents collide
        var canonical = $"{{\"title\":{JsonSerializer.Serialize(title, ContentJson)},\"clauses\":{clausesJson}}}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    /// <summary>
    /// Stores title and clauses and refreshes the hash.
    /// </summary>
    /// <param name="title">Policy title.</param>
    /// <param name="clauses">Clauses.</param>
    /// <param name="nowUtc">Current UTC time.</param>
    private void SetContent(string title, IReadOnlyList<PolicyClause> clauses, DateTime nowUtc)
    {
        Title = title;
        ClausesJson = SerializeClauses(clauses);
        ContentHash = ComputeContentHash(Title, ClausesJson);
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Guards a state transition.
    /// </summary>
    /// <param name="expected">Status the version must be in.</param>
    /// <exception cref="InvalidOperationException">The version is in another status.</exception>
    private void EnsureStatus(ParkingPolicyStatus expected)
    {
        if (Status != expected)
        {
            throw new InvalidOperationException($"Parking policy version {Id} is {Status}, expected {expected}.");
        }
    }
}
