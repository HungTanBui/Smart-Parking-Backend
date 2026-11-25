using FluentValidation;
using MediatR;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Lists all locked attendance periods for a parking lot.
/// </summary>
public sealed record GetAttendanceLocksQuery(Guid LotId) : IRequest<IReadOnlyList<AttendancePeriodLockDto>>;

public class GetAttendanceLocksQueryValidator : AbstractValidator<GetAttendanceLocksQuery>
{
    /// <summary>
    /// Initializes validation rules for <see cref="GetAttendanceLocksQuery"/>.
    /// </summary>
    public GetAttendanceLocksQueryValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
    }
}

public class GetAttendanceLocksHandler : IRequestHandler<GetAttendanceLocksQuery, IReadOnlyList<AttendancePeriodLockDto>>
{
    private readonly IAttendancePeriodLockRepository _locks;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetAttendanceLocksHandler"/> class.
    /// </summary>
    /// <param name="locks">The attendance period lock repository.</param>
    public GetAttendanceLocksHandler(IAttendancePeriodLockRepository locks)
    {
        _locks = locks;
    }

    /// <summary>
    /// Loads all attendance period locks for the lot ordered by start date descending.
    /// </summary>
    /// <param name="request">The locks query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The list of period lock DTOs.</returns>
    public async Task<IReadOnlyList<AttendancePeriodLockDto>> Handle(
        GetAttendanceLocksQuery request,
        CancellationToken cancellationToken)
    {
        var locks = await _locks.GetByLotAsync(request.LotId, cancellationToken);
        return locks.Select(AttendancePeriodLockDto.FromEntity).ToList();
    }
}
