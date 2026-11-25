using FluentValidation;
using MediatR;

namespace SmartParking.Workforce.Application.Features.StaffAttendance;

/// <summary>
/// Requests a random liveness challenge for face capture.
/// </summary>
public sealed record GetFaceChallengeQuery(Guid StaffUserId) : IRequest<FaceChallengeDto>;

/// <summary>
/// Validates the face-challenge request.
/// </summary>
public sealed class GetFaceChallengeQueryValidator : AbstractValidator<GetFaceChallengeQuery>
{
    /// <summary>
    /// Initializes the face-challenge validator.
    /// </summary>
    public GetFaceChallengeQueryValidator()
    {
        RuleFor(x => x.StaffUserId).NotEmpty();
    }
}

/// <summary>
/// Generates one of the supported face liveness directions.
/// </summary>
public sealed class GetFaceChallengeHandler : IRequestHandler<GetFaceChallengeQuery, FaceChallengeDto>
{
    /// <summary>
    /// Returns a randomly selected left or right turn challenge.
    /// </summary>
    /// <param name="request">The challenge request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The generated challenge.</returns>
    public Task<FaceChallengeDto> Handle(
        GetFaceChallengeQuery request,
        CancellationToken cancellationToken)
    {
        var challenge = Random.Shared.Next(2) == 0 ? "turnLeft" : "turnRight";
        return Task.FromResult(new FaceChallengeDto(challenge));
    }
}
