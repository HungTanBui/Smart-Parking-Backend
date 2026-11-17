using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Commands.AcceptLotPolicy;

/// <summary>
/// The customer accepts the policy version in force at a lot. Accepting again is a no-op that returns the first
/// acceptance time.
/// </summary>
/// <param name="LotId">Lot id.</param>
/// <param name="UserId">Signed-in customer.</param>
/// <param name="PolicyVersionId">Version the customer read (must still be the one in force).</param>
/// <remarks>Only active lots take acceptances, whoever the caller is (a deactivated lot cannot be booked).</remarks>
public record AcceptLotPolicyCommand(Guid LotId, Guid UserId, Guid PolicyVersionId) : IRequest<PolicyAcceptanceDto>;

/// <summary>Validates <see cref="AcceptLotPolicyCommand"/>.</summary>
public class AcceptLotPolicyCommandValidator : AbstractValidator<AcceptLotPolicyCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public AcceptLotPolicyCommandValidator()
    {
        RuleFor(x => x.PolicyVersionId).NotEmpty().WithMessage(ParkingPolicyMessages.PolicyVersionRequired);
    }
}

/// <summary>Handles <see cref="AcceptLotPolicyCommand"/>.</summary>
public class AcceptLotPolicyHandler : IRequestHandler<AcceptLotPolicyCommand, PolicyAcceptanceDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingPolicyRepository _policies;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="policies">Policy repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="clock">Clock.</param>
    public AcceptLotPolicyHandler(IParkingLotRepository lots, IParkingPolicyRepository policies, IUnitOfWork unitOfWork, TimeProvider clock)
    {
        _lots = lots;
        _policies = policies;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    /// <summary>
    /// Records the acceptance once per user and version.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The acceptance (first acceptance time when already accepted).</returns>
    /// <exception cref="BusinessRuleException">The version is not the one in force (POLICY_VERSION_OUTDATED).</exception>
    public async Task<PolicyAcceptanceDto> Handle(AcceptLotPolicyCommand request, CancellationToken cancellationToken)
    {
        await ParkingPolicyRules.EnsureLotVisibleAsync(_lots, request.LotId, callerIsAdmin: false, cancellationToken);

        var effective = await ParkingPolicyRules.GetEffectiveAsync(_policies, request.LotId, cancellationToken);
        if (effective.Id != request.PolicyVersionId)
        {
            // The page was opened before the manager published a new version: the customer must read it first
            throw new BusinessRuleException(ParkingPolicyMessages.PolicyVersionOutdated, ParkingPolicyErrorCodes.PolicyVersionOutdated);
        }

        var existing = await _policies.GetAcceptanceAsync(request.UserId, effective.Id, cancellationToken);
        if (existing != null)
        {
            return ToDto(existing);
        }

        var acceptance = ParkingPolicyAcceptance.Create(request.UserId, effective, _clock.GetUtcNow().UtcDateTime);
        await _policies.AddAcceptanceAsync(acceptance, cancellationToken);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // A parallel request (double click, two tabs) inserted it first: keep that record
            var winner = await _policies.GetAcceptanceAsync(request.UserId, effective.Id, cancellationToken);
            if (winner == null)
            {
                throw;
            }

            return ToDto(winner);
        }

        return ToDto(acceptance);
    }

    /// <summary>
    /// Maps an acceptance to its API shape.
    /// </summary>
    /// <param name="acceptance">The acceptance.</param>
    /// <returns>The DTO.</returns>
    private static PolicyAcceptanceDto ToDto(ParkingPolicyAcceptance acceptance) =>
        new(acceptance.PolicyVersionId, true, acceptance.AcceptedAtUtc);
}
