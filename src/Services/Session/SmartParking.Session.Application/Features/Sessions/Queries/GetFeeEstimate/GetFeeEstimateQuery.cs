using MediatR;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetFeeEstimate;

/// <summary>
/// Fee Session would charge at check-out for a stay at a lot from <paramref name="EntryTime"/> to <paramref name="ExitTime"/>,
/// at the normal price (dynamic pricing is decided only when the car enters).
/// </summary>
/// <param name="LotId">The parking lot ID.</param>
/// <param name="EntryTime">Planned entry time (UTC); named like the query parameter so validation errors point at it.</param>
/// <param name="ExitTime">Planned exit time (UTC).</param>
public sealed record GetFeeEstimateQuery(Guid LotId, DateTime EntryTime, DateTime ExitTime) : IRequest<FeeEstimateDto>;
