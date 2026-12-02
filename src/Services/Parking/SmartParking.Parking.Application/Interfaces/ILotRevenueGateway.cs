using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Interfaces;

/// <summary>
/// Gateway to Payment Service for aggregated lot revenue and recent payment rows.
/// </summary>
public interface ILotRevenueGateway
{
    /// <summary>
    /// Queries aggregated net revenue, method breakdown, and recent payments for a parking lot.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="fromUtc">Optional range start in UTC.</param>
    /// <param name="toUtc">Optional range end in UTC.</param>
    /// <param name="recentLimit">Maximum number of recent transactions to include.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated <see cref="DashboardRevenueDto"/>, or <c>null</c> when Payment Service is unavailable.</returns>
    Task<DashboardRevenueDto?> GetLotRevenueAsync(
        Guid parkingLotId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        int recentLimit = 25,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Queries period-scoped revenue breakdowns and full transaction ledger for dashboard Excel export.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="fromUtc">Optional inclusive lower UTC bound.</param>
    /// <param name="toUtc">Optional exclusive upper UTC bound.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Period-scoped <see cref="LotRevenueReportDto"/>, or <c>null</c> when Payment Service is unavailable.</returns>
    Task<LotRevenueReportDto?> GetLotRevenueReportAsync(
        Guid parkingLotId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default);
}
