using System.Globalization;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Staff;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Shared.Grpc.Identity;

namespace SmartParking.Parking.Infrastructure.Identity;

/// <summary>
/// <see cref="IStaffDirectory"/> backed by the Identity gRPC service (<c>GetUserById</c>). A lot has only a few
/// staff (one lot per staff member), so one call per id, in parallel, is enough.
/// </summary>
public class IdentityStaffDirectory : IStaffDirectory
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    private readonly IdentityGrpc.IdentityGrpcClient _client;
    private readonly ILogger<IdentityStaffDirectory> _logger;

    /// <summary>Creates the directory over the shared Identity gRPC client.</summary>
    public IdentityStaffDirectory(IdentityGrpc.IdentityGrpcClient client, ILogger<IdentityStaffDirectory> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <summary>
    /// Fetches every id in parallel. NotFound / InvalidArgument only drop that id; any other failure (Identity
    /// down, timeout) marks the result unavailable so the page can say the names could not be loaded.
    /// </summary>
    public async Task<StaffDirectoryResult> GetByIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var lookups = await Task.WhenAll(userIds.Distinct().Select(id => LookupAsync(id, cancellationToken)));

        var found = lookups.Where(l => l.Info != null).ToDictionary(l => l.Info!.UserId, l => l.Info!);
        return new StaffDirectoryResult(found, Available: lookups.All(l => l.Reachable));
    }

    private async Task<(StaffBasicInfo? Info, bool Reachable)> LookupAsync(Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.GetUserByIdAsync(
                new GetUserByIdRequest { UserId = userId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return (ToInfo(userId, response), true);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.NotFound or StatusCode.InvalidArgument)
        {
            return (null, true);
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Identity gRPC GetUserById failed for {UserId} ({StatusCode})", userId, ex.StatusCode);
            return (null, false);
        }
    }

    /// <summary>One profile, or null for an unknown id; Identity down is an error here (see the interface).</summary>
    public async Task<StaffBasicInfo?> FindAsync(Guid userId, CancellationToken cancellationToken)
    {
        var (info, reachable) = await LookupAsync(userId, cancellationToken);
        return reachable ? info : throw new ServiceUnavailableException(ManagerStaffMessages.IdentityUnavailable);
    }

    /// <summary>Active Staff from Identity's <c>ListActiveStaff</c>, sorted by name.</summary>
    public async Task<IReadOnlyList<StaffBasicInfo>> ListActiveStaffAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.ListActiveStaffAsync(
                new ListActiveStaffRequest(),
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return response.Staff
                .Where(s => Guid.TryParse(s.UserId, out _))
                .Select(s => new StaffBasicInfo(
                    Guid.Parse(s.UserId), s.FullName, BlankToNull(s.PhoneNumber), IsActive: true, Role: "Staff"))
                .OrderBy(s => s.FullName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Identity gRPC ListActiveStaff failed ({StatusCode})", ex.StatusCode);
            throw new ServiceUnavailableException(ManagerStaffMessages.IdentityUnavailable);
        }
    }

    /// <summary>
    /// Converts a gRPC <see cref="GetUserByIdResponse"/> into a <see cref="StaffBasicInfo"/> record.
    /// </summary>
    /// <param name="userId">The staff user identifier.</param>
    /// <param name="response">The gRPC response returned by Identity.</param>
    /// <returns>The mapped staff basic info.</returns>
    private static StaffBasicInfo ToInfo(Guid userId, GetUserByIdResponse response) =>
        new(
            userId,
            response.FullName,
            BlankToNull(response.PhoneNumber),
            response.IsActive,
            response.Role,
            ParseUtc(response.CreatedAtUtc),
            BlankToNull(response.AvatarUrl));

    /// <summary>
    /// Parses an ISO-8601 UTC timestamp string returned over gRPC, returning null if blank or invalid.
    /// </summary>
    /// <param name="value">The raw ISO-8601 timestamp string.</param>
    /// <returns>The parsed UTC <see cref="DateTime"/>, or null.</returns>
    private static DateTime? ParseUtc(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed.ToUniversalTime()
            : null;

    /// <summary>
    /// Returns null for blank strings; otherwise returns the non-empty value.
    /// </summary>
    /// <param name="value">The raw string value.</param>
    /// <returns>Null if whitespace; otherwise the original value.</returns>
    private static string? BlankToNull(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
