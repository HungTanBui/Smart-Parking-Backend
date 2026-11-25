using FluentValidation;
using SmartParking.Session.Application.Common.Constants;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetFeeEstimate;

/// <summary>
/// Validator for <see cref="GetFeeEstimateQuery"/>: a lot, exit after entry, at most 7 days (the hourly booking limit, also used by Navi).
/// </summary>
public class GetFeeEstimateQueryValidator : AbstractValidator<GetFeeEstimateQuery>
{
    /// <summary>Longest stay that can be estimated, the same limit Navi applies.</summary>
    public const int MaxEstimateHours = 7 * 24;

    /// <summary>Times outside this range are typos and would overflow the local-time conversion of the calculator.</summary>
    public static readonly DateTime EarliestTime = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime LatestTime = new(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public GetFeeEstimateQueryValidator()
    {
        RuleFor(x => x.LotId)
            .NotEqual(Guid.Empty)
            .WithMessage(FeeEstimateMessages.LotIdRequired);

        RuleFor(x => x.EntryTime)
            .InclusiveBetween(EarliestTime, LatestTime)
            .WithMessage(FeeEstimateMessages.TimeOutOfRange);

        RuleFor(x => x.ExitTime)
            .InclusiveBetween(EarliestTime, LatestTime)
            .WithMessage(FeeEstimateMessages.TimeOutOfRange);

        RuleFor(x => x.ExitTime)
            .GreaterThan(x => x.EntryTime)
            .WithMessage(FeeEstimateMessages.ExitMustBeAfterEntry);

        RuleFor(x => x.ExitTime)
            .Must((query, exit) => exit - query.EntryTime <= TimeSpan.FromHours(MaxEstimateHours))
            .When(x => x.ExitTime > x.EntryTime)
            .WithMessage(FeeEstimateMessages.DurationTooLong);
    }
}
