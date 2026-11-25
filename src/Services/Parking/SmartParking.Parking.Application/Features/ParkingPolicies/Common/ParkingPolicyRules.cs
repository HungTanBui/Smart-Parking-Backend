using System.Globalization;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using NotFoundException = SmartParking.Parking.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Common;

/// <summary>Lookups, access checks and mapping shared by the parking policy use cases.</summary>
public static class ParkingPolicyRules
{
    public const int MaxTitleLength = 200;
    public const int MinClauses = 1;
    public const int MaxClauses = 30;
    public const int MaxClauseTitleLength = 200;
    public const int MaxClauseBodyLength = 2000;

    /// <summary>
    /// 404 when the lot does not exist; a deactivated lot is only visible to admins (as everywhere in Parking).
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="lotId">Lot id from the route.</param>
    /// <param name="callerIsAdmin">The caller is an admin.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the lot is known to be visible.</returns>
    /// <exception cref="NotFoundException">The lot is missing or hidden from the caller.</exception>
    public static async Task EnsureLotVisibleAsync(IParkingLotRepository lots, Guid lotId, bool callerIsAdmin, CancellationToken cancellationToken)
    {
        var lot = await lots.GetSummaryAsync(lotId, cancellationToken);
        if (lot == null || (!lot.IsActive && !callerIsAdmin))
        {
            throw LotNotFound();
        }
    }

    /// <summary>
    /// 404 when the lot does not exist, 403 when the caller is neither an admin nor the lot's manager.
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="lotAccess">Per-lot access rules.</param>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="lotId">Lot id from the route.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the caller may manage the lot's policy.</returns>
    /// <exception cref="NotFoundException">The lot does not exist.</exception>
    /// <exception cref="ForbiddenException">The caller does not manage the lot.</exception>
    public static async Task EnsureCanManageAsync(
        IParkingLotRepository lots, LotAccess lotAccess, LotCaller caller, Guid lotId, CancellationToken cancellationToken)
    {
        _ = await lots.GetSummaryAsync(lotId, cancellationToken) ?? throw LotNotFound();

        if (!await lotAccess.CanManageAsync(caller, lotId, cancellationToken))
        {
            throw new ForbiddenException(ParkingLotMessages.Forbidden);
        }
    }

    /// <summary>
    /// The version in force at a lot: its own published version, otherwise the SPACEIN default.
    /// </summary>
    /// <param name="policies">Policy repository.</param>
    /// <param name="lotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The version in force.</returns>
    public static async Task<ParkingPolicyVersion> GetEffectiveAsync(IParkingPolicyRepository policies, Guid lotId, CancellationToken cancellationToken) =>
        await policies.GetByStatusAsync(lotId, ParkingPolicyStatus.Published, cancellationToken)
        ?? await GetDefaultAsync(policies, cancellationToken);

    /// <summary>
    /// The SPACEIN default policy in force.
    /// </summary>
    /// <param name="policies">Policy repository.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The default version.</returns>
    /// <exception cref="InvalidOperationException">The seeded default is missing (database not migrated).</exception>
    public static async Task<ParkingPolicyVersion> GetDefaultAsync(IParkingPolicyRepository policies, CancellationToken cancellationToken) =>
        await policies.GetByStatusAsync(null, ParkingPolicyStatus.Published, cancellationToken)
        ?? throw new InvalidOperationException("The default parking policy is missing; apply the AddParkingPolicies migration.");

    /// <summary>
    /// Builds the manager view of a lot's policy after any change.
    /// </summary>
    /// <param name="policies">Policy repository.</param>
    /// <param name="lotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Published version, draft and default policy.</returns>
    public static async Task<ManagerLotPolicyDto> BuildManagerViewAsync(IParkingPolicyRepository policies, Guid lotId, CancellationToken cancellationToken)
    {
        var published = await policies.GetByStatusAsync(lotId, ParkingPolicyStatus.Published, cancellationToken);
        var draft = await policies.GetByStatusAsync(lotId, ParkingPolicyStatus.Draft, cancellationToken);
        var defaultPolicy = await GetDefaultAsync(policies, cancellationToken);

        return new ManagerLotPolicyDto(
            published == null ? null : ToDto(published),
            draft == null ? null : ToDraftDto(draft),
            ToDto(defaultPolicy));
    }

    /// <summary>
    /// Maps a version to its API shape.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The DTO.</returns>
    public static LotPolicyDto ToDto(ParkingPolicyVersion version) => new(
        version.Id,
        version.ParkingLotId,
        version.ParkingLotId == null,
        version.VersionNumber,
        version.Title,
        ToClauseDtos(version),
        version.PublishedAtUtc);

    /// <summary>
    /// Publication time of a version that left the draft state.
    /// </summary>
    /// <param name="version">A published or superseded version.</param>
    /// <returns>The publication time (UTC).</returns>
    /// <exception cref="InvalidOperationException">The version was never published.</exception>
    public static DateTime PublishedAtOf(ParkingPolicyVersion version) =>
        version.PublishedAtUtc ?? throw new InvalidOperationException($"Parking policy version {version.Id} was never published.");

    /// <summary>
    /// When a version was taken out of force. A superseded version is never changed again, so its last update
    /// (set by <see cref="ParkingPolicyVersion.Supersede"/>) is that moment.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The time (UTC), or null when the version is not superseded.</returns>
    public static DateTime? SupersededAtOf(ParkingPolicyVersion version) =>
        version.Status == ParkingPolicyStatus.Superseded ? version.UpdatedAtUtc : null;

    /// <summary>
    /// Maps a draft to its API shape.
    /// </summary>
    /// <param name="draft">The draft.</param>
    /// <returns>The DTO.</returns>
    public static DraftLotPolicyDto ToDraftDto(ParkingPolicyVersion draft) => new(
        draft.Id,
        draft.ParkingLotId,
        draft.ParkingLotId == null,
        draft.VersionNumber,
        draft.Title,
        ToClauseDtos(draft),
        null,
        draft.UpdatedAtUtc);

    /// <summary>
    /// True when the text has no control character other than line feed and tab, and no invisible format
    /// character (zero-width spaces, bidirectional overrides and isolates, soft hyphen...), which could hide or
    /// reorder the text a customer agrees to.
    /// </summary>
    /// <param name="value">Text to check; null counts as clean (emptiness is checked separately).</param>
    /// <returns>Whether the text is free of forbidden control and format characters.</returns>
    public static bool HasNoControlCharacters(string? value) =>
        value == null || value.All(c =>
            (!char.IsControl(c) || c == '\n' || c == '\t') &&
            char.GetUnicodeCategory(c) != UnicodeCategory.Format);

    /// <summary>
    /// Turns Windows (CR LF) and old Mac (CR) line breaks into line feeds, so text pasted from Word or Windows
    /// is stored and validated with one kind of line break.
    /// </summary>
    /// <param name="value">Text from the editor; null stays null.</param>
    /// <returns>The text with only line feeds as line breaks.</returns>
    public static string? NormalizeLineBreaks(string? value) =>
        value?.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>
    /// 404 error for a missing lot.
    /// </summary>
    /// <returns>The exception to throw.</returns>
    public static NotFoundException LotNotFound() =>
        new(ParkingPolicyErrorCodes.ParkingLotNotFound, "lotId", ParkingLotMessages.LotNotFound);

    /// <summary>
    /// Maps stored clauses to DTOs.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The clause DTOs.</returns>
    private static IReadOnlyList<PolicyClauseDto> ToClauseDtos(ParkingPolicyVersion version) =>
        version.GetClauses().Select(c => new PolicyClauseDto(c.Title, c.Body)).ToList();
}
