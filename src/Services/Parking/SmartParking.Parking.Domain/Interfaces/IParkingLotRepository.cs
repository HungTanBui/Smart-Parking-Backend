using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Interfaces;

public interface IParkingLotRepository
{
    Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ParkingLot?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>All lots, oldest first (the first one is the seeded 3D lot used by facility-info).</summary>
    Task<IEnumerable<ParkingLot>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<ParkingLot?> GetFullFacilityDetailsAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(ParkingLot lot, CancellationToken cancellationToken = default);

    /// <summary>Tracked lot without navigation collections, for updates.</summary>
    Task<ParkingLot?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Read-only lot without navigation collections.</summary>
    Task<ParkingLot?> GetSummaryAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>Existing codes equal to <paramref name="baseCode"/> or starting with "<paramref name="baseCode"/>-".</summary>
    Task<IReadOnlyList<string>> GetCodesWithPrefixAsync(string baseCode, CancellationToken cancellationToken = default);

    /// <summary>Whether another active lot has the same name and address (case-insensitive).</summary>
    Task<bool> ActiveNameAddressExistsAsync(string name, string address, Guid? excludeLotId, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<ParkingLot> Items, int TotalCount)> SearchAsync(ParkingLotSearchCriteria criteria, CancellationToken cancellationToken = default);
}

/// <summary>
/// List filter. <see cref="Search"/> matches name or address ignoring case and Vietnamese accents.
/// </summary>
public sealed record ParkingLotSearchCriteria(
    string? Search,
    ParkingLotStatus? Status,
    bool IncludeInactive,
    int Page,
    int PageSize);
