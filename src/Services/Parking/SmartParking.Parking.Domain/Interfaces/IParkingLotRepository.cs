using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>
/// Repository quản lý truy xuất và thao tác dữ liệu thực thể bãi đỗ xe (<see cref="ParkingLot"/>).
/// </summary>
public interface IParkingLotRepository
{
    /// <summary>Lấy thông tin bãi đỗ xe theo Id kèm danh sách tầng và khu vực.</summary>
    Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Lấy thông tin bãi đỗ xe theo mã định danh duy nhất (Code).</summary>
    Task<ParkingLot?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>All lots, oldest first (the first one is the seeded 3D lot used by facility-info).</summary>
    Task<IEnumerable<ParkingLot>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Lấy toàn bộ chi tiết cơ sở hạ tầng (tầng, khu vực, danh sách ô đỗ) của bãi xe.</summary>
    Task<ParkingLot?> GetFullFacilityDetailsAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads a read-only parking lot and its floors for a facility summary.</summary>
    /// <param name="lotIdOrCode">Trimmed lot ID or code, or null or empty for the oldest lot.</param>
    /// <param name="cancellationToken">Cancellation token for the query.</param>
    /// <returns>The matching lot with its floors, or null if no lot matches.</returns>
    Task<ParkingLot?> GetFacilitySummaryAsync(string? lotIdOrCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads read-only active parking lots and their floors matching a collection of lot IDs or codes in a single query.
    /// </summary>
    /// <param name="lotIdsOrCodes">Trimmed lot IDs or codes; empty returns all active lots.</param>
    /// <param name="cancellationToken">Cancellation token for the query.</param>
    /// <returns>Active matching parking lots with their floors loaded.</returns>
    Task<IReadOnlyList<ParkingLot>> GetFacilitySummariesAsync(
        IReadOnlyCollection<string> lotIdsOrCodes,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ParkingLot>>(Array.Empty<ParkingLot>());

    /// <summary>Thêm một bãi đỗ xe mới vào cơ sở dữ liệu.</summary>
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

    /// <summary>True when the lot exists (active or not) and is assigned to this manager.</summary>
    Task<bool> IsManagedByAsync(Guid lotId, Guid managerId, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<ParkingLot> Items, int TotalCount)> SearchAsync(ParkingLotSearchCriteria criteria, CancellationToken cancellationToken = default);

    /// <summary>Tất cả bãi đỗ xe thoả mãn tiêu chí tìm kiếm cơ bản (không phân trang), phục vụ lọc và sắp xếp nâng cao.</summary>
    Task<IReadOnlyList<ParkingLot>> SearchMatchingAsync(ParkingLotSearchCriteria criteria, CancellationToken cancellationToken = default);
}

/// <summary>
/// List filter. <see cref="Search"/> matches name or address ignoring case and Vietnamese accents.
/// </summary>
public sealed record ParkingLotSearchCriteria(
    string? Search,
    ParkingLotStatus? Status,
    bool IncludeInactive,
    int Page,
    int PageSize,
    double? UserLatitude = null,
    double? UserLongitude = null,
    double? RadiusMeters = null,
    long? MinPrice = null,
    long? MaxPrice = null,
    bool? HasAvailableSlots = null,
    bool? HasEvCharging = null,
    string? SortBy = null,
    string? SortOrder = null,
    Guid? ManagerId = null);
