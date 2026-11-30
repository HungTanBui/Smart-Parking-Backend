using System.Globalization;
using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Dashboard;

/// <summary>
/// Queries available Vietnam-time calendar years and months containing recorded traffic or revenue for a lot.
/// </summary>
/// <param name="LotId">Target parking lot identifier.</param>
public sealed record GetLotDashboardExportOptionsQuery(Guid LotId) : IRequest<LotDashboardExportOptionsDto>;

/// <summary>
/// Handles <see cref="GetLotDashboardExportOptionsQuery"/> by merging distinct activity years and months
/// from Parking slot status history and Payment Service revenue records.
/// </summary>
public sealed class GetLotDashboardExportOptionsHandler : IRequestHandler<GetLotDashboardExportOptionsQuery, LotDashboardExportOptionsDto>
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    private readonly IParkingLotRepository _lots;
    private readonly IParkingSlotRepository _slots;
    private readonly ILotRevenueGateway? _revenueGateway;

    /// <summary>
    /// Initializes a new instance of <see cref="GetLotDashboardExportOptionsHandler"/>.
    /// </summary>
    /// <param name="lots">Parking lot repository.</param>
    /// <param name="slots">Parking slot and history repository.</param>
    /// <param name="revenueGateway">Optional Payment Service gRPC gateway.</param>
    public GetLotDashboardExportOptionsHandler(
        IParkingLotRepository lots,
        IParkingSlotRepository slots,
        ILotRevenueGateway? revenueGateway = null)
    {
        _lots = lots;
        _slots = slots;
        _revenueGateway = revenueGateway;
    }

    /// <summary>
    /// Collects distinct available years and months (<c>yyyy-MM</c>) in descending order for Excel export filtering.
    /// </summary>
    /// <param name="request">Query containing the target lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see cref="LotDashboardExportOptionsDto"/> containing sorted years and months.</returns>
    public async Task<LotDashboardExportOptionsDto> Handle(
        GetLotDashboardExportOptionsQuery request,
        CancellationToken cancellationToken)
    {
        var lot = await _lots.GetSummaryAsync(request.LotId, cancellationToken) ?? throw ParkingLotErrors.NotFound();

        var revenueTask = _revenueGateway != null
            ? _revenueGateway.GetLotRevenueAsync(lot.Id, null, null, recentLimit: 1, cancellationToken)
            : Task.FromResult<DashboardRevenueDto?>(null);

        var timestamps = await _slots.GetStatusHistoryTimestampsOfLotAsync(lot.Id, cancellationToken);
        var revenue = await revenueTask;

        var yearSet = new HashSet<int>();
        var monthSet = new HashSet<string>(StringComparer.Ordinal);

        foreach (var utc in timestamps)
        {
            var local = DateTime.SpecifyKind(utc, DateTimeKind.Utc) + VietnamOffset;
            yearSet.Add(local.Year);
            monthSet.Add(local.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        }

        if (revenue?.AvailableYears != null)
        {
            foreach (var y in revenue.AvailableYears)
            {
                yearSet.Add(y);
            }
        }

        if (revenue?.AvailableMonths != null)
        {
            foreach (var m in revenue.AvailableMonths)
            {
                if (!string.IsNullOrWhiteSpace(m))
                {
                    monthSet.Add(m.Trim());
                }
            }
        }

        var years = yearSet.OrderByDescending(y => y).ToList();
        var months = monthSet.OrderByDescending(m => m, StringComparer.Ordinal).ToList();

        return new LotDashboardExportOptionsDto(years, months);
    }
}
