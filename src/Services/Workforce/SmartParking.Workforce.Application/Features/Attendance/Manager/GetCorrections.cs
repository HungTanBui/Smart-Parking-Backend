using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Lists attendance correction requests for a parking lot filtered by status (defaults to Pending).
/// </summary>
public sealed record GetCorrectionsQuery(
    Guid LotId,
    string? Status = "Pending") : IRequest<IReadOnlyList<CorrectionDto>>;

public class GetCorrectionsQueryValidator : AbstractValidator<GetCorrectionsQuery>
{
    /// <summary>
    /// Initializes validation rules for <see cref="GetCorrectionsQuery"/>.
    /// </summary>
    public GetCorrectionsQueryValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();

        RuleFor(x => x.Status)
            .Must(s => string.IsNullOrWhiteSpace(s) || Enum.TryParse<CorrectionStatus>(s.Trim(), ignoreCase: true, out _));
    }
}

public class GetCorrectionsHandler : IRequestHandler<GetCorrectionsQuery, IReadOnlyList<CorrectionDto>>
{
    private readonly IAttendanceCorrectionRepository _corrections;
    private readonly IStaffDirectory _directory;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetCorrectionsHandler"/> class.
    /// </summary>
    /// <param name="corrections">The attendance correction repository.</param>
    /// <param name="directory">The staff directory client.</param>
    public GetCorrectionsHandler(
        IAttendanceCorrectionRepository corrections,
        IStaffDirectory directory)
    {
        _corrections = corrections;
        _directory = directory;
    }

    /// <summary>
    /// Loads corrections of the lot for the requested status and enriches them with staff names from Identity.
    /// </summary>
    /// <param name="request">The corrections query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching correction DTOs.</returns>
    public async Task<IReadOnlyList<CorrectionDto>> Handle(
        GetCorrectionsQuery request,
        CancellationToken cancellationToken)
    {
        var status = string.IsNullOrWhiteSpace(request.Status)
            ? CorrectionStatus.Pending
            : Enum.Parse<CorrectionStatus>(request.Status.Trim(), ignoreCase: true);

        var corrections = await _corrections.GetByLotAndStatusAsync(request.LotId, status, cancellationToken);
        if (corrections.Count == 0)
        {
            return [];
        }

        var staffIds = corrections.Select(c => c.StaffUserId).Distinct().ToList();
        var directory = await _directory.GetByIdsAsync(staffIds, cancellationToken);

        return corrections
            .Select(c =>
            {
                directory.Found.TryGetValue(c.StaffUserId, out var info);
                return CorrectionDto.From(c, info?.FullName);
            })
            .ToList();
    }
}
