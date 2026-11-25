using MediatR;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Requests the shift definitions belonging to a parking lot.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="IncludeInactive">Whether inactive shifts should be returned.</param>
public sealed record GetLotShiftsQuery(Guid LotId, bool IncludeInactive) : IRequest<IReadOnlyList<ShiftDto>>;

/// <summary>
/// Handles manager shift-list queries.
/// </summary>
public sealed class GetLotShiftsHandler : IRequestHandler<GetLotShiftsQuery, IReadOnlyList<ShiftDto>>
{
    private readonly IShiftRepository _shifts;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetLotShiftsHandler"/> class.
    /// </summary>
    /// <param name="shifts">The shift repository.</param>
    public GetLotShiftsHandler(IShiftRepository shifts)
    {
        _shifts = shifts;
    }

    /// <summary>
    /// Returns the lot's shifts ordered by their local start time.
    /// </summary>
    /// <param name="request">The shift-list query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching shift DTOs.</returns>
    public async Task<IReadOnlyList<ShiftDto>> Handle(GetLotShiftsQuery request, CancellationToken cancellationToken)
    {
        var shifts = await _shifts.GetByLotAsync(request.LotId, request.IncludeInactive, cancellationToken);
        return shifts.Select(ShiftDto.From).ToList();
    }
}
