using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Commands.SaveLotPolicyDraft;

/// <summary>One clause as sent by the editor (not trusted yet).</summary>
/// <param name="Title">Clause heading.</param>
/// <param name="Body">Clause content.</param>
public sealed record PolicyClauseInput(string? Title, string? Body)
{
    // Normalized on construction, so the validator and the handler only ever see line feeds.

    /// <summary>Clause heading with line breaks normalized to line feeds.</summary>
    public string? Title { get; init; } = ParkingPolicyRules.NormalizeLineBreaks(Title);

    /// <summary>Clause content with line breaks normalized to line feeds.</summary>
    public string? Body { get; init; } = ParkingPolicyRules.NormalizeLineBreaks(Body);
}

/// <summary>
/// Creates or replaces the lot's draft policy. Nothing changes for customers until the draft is published.
/// </summary>
/// <param name="Caller">The signed-in caller.</param>
/// <param name="LotId">Lot id.</param>
/// <param name="Title">Policy title.</param>
/// <param name="Clauses">Clauses in display order.</param>
public record SaveLotPolicyDraftCommand(LotCaller Caller, Guid LotId, string? Title, IReadOnlyList<PolicyClauseInput?>? Clauses)
    : IRequest<ManagerLotPolicyDto>
{
    /// <summary>Policy title with line breaks normalized to line feeds (before validation runs).</summary>
    public string? Title { get; init; } = ParkingPolicyRules.NormalizeLineBreaks(Title);
}

/// <summary>
/// Shape of the draft: lengths are counted after trimming; control characters other than line feed and tab are
/// rejected (they break rendering and can hide text).
/// </summary>
public class SaveLotPolicyDraftCommandValidator : AbstractValidator<SaveLotPolicyDraftCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public SaveLotPolicyDraftCommandValidator()
    {
        RuleFor(x => x.Title)
            .Cascade(CascadeMode.Stop)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage(ParkingPolicyMessages.TitleRequired)
            .Must(t => t!.Trim().Length <= ParkingPolicyRules.MaxTitleLength).WithMessage(ParkingPolicyMessages.TitleTooLong)
            .Must(ParkingPolicyRules.HasNoControlCharacters).WithMessage(ParkingPolicyMessages.ControlCharacters);

        RuleFor(x => x.Clauses)
            .Cascade(CascadeMode.Stop)
            .Must(c => c is { Count: >= ParkingPolicyRules.MinClauses }).WithMessage(ParkingPolicyMessages.ClausesRequired)
            .Must(c => c!.Count <= ParkingPolicyRules.MaxClauses).WithMessage(ParkingPolicyMessages.TooManyClauses);

        RuleForEach(x => x.Clauses)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(ParkingPolicyMessages.ClauseRequired)
            .ChildRules(clause =>
            {
                // camelCase leaf names: the error key becomes "clauses[0].title" like the request body
                clause.RuleFor(c => c!.Title)
                    .Cascade(CascadeMode.Stop)
                    .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage(ParkingPolicyMessages.ClauseTitleRequired)
                    .Must(t => t!.Trim().Length <= ParkingPolicyRules.MaxClauseTitleLength).WithMessage(ParkingPolicyMessages.ClauseTitleTooLong)
                    .Must(ParkingPolicyRules.HasNoControlCharacters).WithMessage(ParkingPolicyMessages.ControlCharacters)
                    .OverridePropertyName("title");

                clause.RuleFor(c => c!.Body)
                    .Cascade(CascadeMode.Stop)
                    .Must(b => !string.IsNullOrWhiteSpace(b)).WithMessage(ParkingPolicyMessages.ClauseBodyRequired)
                    .Must(b => b!.Trim().Length <= ParkingPolicyRules.MaxClauseBodyLength).WithMessage(ParkingPolicyMessages.ClauseBodyTooLong)
                    .Must(ParkingPolicyRules.HasNoControlCharacters).WithMessage(ParkingPolicyMessages.ControlCharacters)
                    .OverridePropertyName("body");
            });
    }
}

/// <summary>Handles <see cref="SaveLotPolicyDraftCommand"/>.</summary>
public class SaveLotPolicyDraftHandler : IRequestHandler<SaveLotPolicyDraftCommand, ManagerLotPolicyDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingPolicyRepository _policies;
    private readonly LotAccess _lotAccess;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="policies">Policy repository.</param>
    /// <param name="lotAccess">Per-lot access rules.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="clock">Clock.</param>
    public SaveLotPolicyDraftHandler(
        IParkingLotRepository lots, IParkingPolicyRepository policies, LotAccess lotAccess, IUnitOfWork unitOfWork, TimeProvider clock)
    {
        _lots = lots;
        _policies = policies;
        _lotAccess = lotAccess;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    /// <summary>
    /// Updates the existing draft or starts one.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The manager view after saving.</returns>
    /// <exception cref="ConflictException">Another request created, published or discarded the draft at the same moment.</exception>
    public async Task<ManagerLotPolicyDto> Handle(SaveLotPolicyDraftCommand request, CancellationToken cancellationToken)
    {
        await ParkingPolicyRules.EnsureCanManageAsync(_lots, _lotAccess, request.Caller, request.LotId, cancellationToken);

        var now = _clock.GetUtcNow().UtcDateTime;
        var title = request.Title!.Trim();
        var clauses = request.Clauses!
            .Select(c => new PolicyClause(c!.Title!.Trim(), c.Body!.Trim()))
            .ToList();

        var draft = await _policies.GetByStatusAsync(request.LotId, ParkingPolicyStatus.Draft, cancellationToken);
        if (draft == null)
        {
            var nextNumber = await _policies.GetLatestPublishedVersionNumberAsync(request.LotId, cancellationToken) + 1;
            await _policies.AddVersionAsync(ParkingPolicyVersion.CreateDraft(request.LotId, nextNumber, title, clauses, now), cancellationToken);
        }
        else
        {
            draft.UpdateDraft(title, clauses, now);
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is UniqueConstraintViolationException or ConcurrencyException)
        {
            // Unique index: another request created the draft. Concurrency token: the draft was published or
            // discarded after we read it, and the published version must not be overwritten.
            throw new ConflictException(ParkingPolicyMessages.ConcurrentUpdate);
        }

        return await ParkingPolicyRules.BuildManagerViewAsync(_policies, request.LotId, cancellationToken);
    }
}
