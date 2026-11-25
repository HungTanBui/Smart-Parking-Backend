using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.DTOs;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Commands.AcceptLotPolicy;
using SmartParking.Parking.Application.Features.ParkingPolicies.Commands.DiscardLotPolicyDraft;
using SmartParking.Parking.Application.Features.ParkingPolicies.Commands.PublishLotPolicy;
using SmartParking.Parking.Application.Features.ParkingPolicies.Commands.ResetLotPolicyToDefault;
using SmartParking.Parking.Application.Features.ParkingPolicies.Commands.SaveLotPolicyDraft;
using SmartParking.Parking.Application.Features.ParkingPolicies.Queries.GetLotPolicyForCustomer;
using SmartParking.Parking.Application.Features.ParkingPolicies.Queries.GetLotPolicyForManager;
using SmartParking.Parking.Application.Features.ParkingPolicies.Queries.GetLotPolicyHistory;
using SmartParking.Parking.Application.Features.ParkingPolicies.Queries.GetLotPolicyVersion;

namespace SmartParking.Parking.API.Controllers;

/// <summary>
/// Per-lot parking policy and one-time customer consent. Customers (any signed-in role) read the policy in force
/// and accept it; the lot's manager (or an admin) edits a draft and publishes it as a new version.
/// Unlike the other manager controllers this one does not use <see cref="ManagedLotAccessFilter"/>: admins must
/// reach every lot and another manager's lot answers 403, so the handlers check access with LotAccess.
/// </summary>
[ApiController]
[Route("api/v1/manager/parking-lots/{lotId:guid}/policy")]
[Authorize]
public class ParkingLotPolicyController : ApiControllerBase
{
    private const string LotManagerRoles = AuthorizationPolicies.AdminRole + "," + AuthorizationPolicies.ManagerRole;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    public ParkingLotPolicyController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Policy in force at the lot (its own, otherwise the SPACEIN default) and whether the caller accepted it.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the policy and the acceptance state.</returns>
    [HttpGet("/api/v1/parking-lots/{lotId:guid}/policy")]
    [ProducesResponseType(typeof(ApiResponse<CustomerLotPolicyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetForCustomer(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<CustomerLotPolicyDto>.Ok(
            await Sender.Send(new GetLotPolicyForCustomerQuery(lotId, GetUserId(), IsAdmin()), cancellationToken)));

    /// <summary>
    /// The caller accepts the version in force; accepting again keeps the first acceptance time.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="request">Accepted version.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the acceptance.</returns>
    [HttpPost("/api/v1/parking-lots/{lotId:guid}/policy/acceptances")]
    [ProducesResponseType(typeof(ApiResponse<PolicyAcceptanceDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Accept(Guid lotId, [FromBody] AcceptLotPolicyRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new AcceptLotPolicyCommand(lotId, GetUserId(), request.PolicyVersionId ?? Guid.Empty), cancellationToken);
        return Ok(ApiResponse<PolicyAcceptanceDto>.Ok(result, ParkingPolicyMessages.Accepted));
    }

    /// <summary>
    /// The lot's own published version, its draft and the SPACEIN default.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the manager view.</returns>
    [HttpGet]
    [Authorize(Roles = LotManagerRoles)]
    [ProducesResponseType(typeof(ApiResponse<ManagerLotPolicyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetForManager(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<ManagerLotPolicyDto>.Ok(
            await Sender.Send(new GetLotPolicyForManagerQuery(GetLotCaller(), lotId), cancellationToken)));

    /// <summary>
    /// The lot's own published and superseded versions, newest first (no draft, no SPACEIN default),
    /// at most the 100 newest.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the history, empty when the lot has never published a policy.</returns>
    [HttpGet("history")]
    [Authorize(Roles = LotManagerRoles)]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<PolicyHistoryItemDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<IReadOnlyList<PolicyHistoryItemDto>>.Ok(
            await Sender.Send(new GetLotPolicyHistoryQuery(GetLotCaller(), lotId), cancellationToken)));

    /// <summary>
    /// Full content of one of the lot's published or superseded versions.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="policyVersionId">Version id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the version, 404 POLICY_VERSION_NOT_FOUND when it is not one of the lot's published versions.</returns>
    [HttpGet("versions/{policyVersionId:guid}")]
    [Authorize(Roles = LotManagerRoles)]
    [ProducesResponseType(typeof(ApiResponse<PolicyVersionDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetVersion(Guid lotId, Guid policyVersionId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<PolicyVersionDetailDto>.Ok(
            await Sender.Send(new GetLotPolicyVersionQuery(GetLotCaller(), lotId, policyVersionId), cancellationToken)));

    /// <summary>
    /// Creates or replaces the lot's draft.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="request">Draft title and clauses.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the manager view.</returns>
    [HttpPut("draft")]
    [Authorize(Roles = LotManagerRoles)]
    [ProducesResponseType(typeof(ApiResponse<ManagerLotPolicyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveDraft(Guid lotId, [FromBody] SaveLotPolicyDraftRequest request, CancellationToken cancellationToken)
    {
        var clauses = request.Clauses?
            .Select(c => c == null ? null : new PolicyClauseInput(c.Title, c.Body))
            .ToList();
        var result = await Sender.Send(new SaveLotPolicyDraftCommand(GetLotCaller(), lotId, request.Title, clauses), cancellationToken);
        return Ok(ApiResponse<ManagerLotPolicyDto>.Ok(result, ParkingPolicyMessages.DraftSaved));
    }

    /// <summary>
    /// Publishes the draft as the lot's new version.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the manager view.</returns>
    [HttpPost("publish")]
    [Authorize(Roles = LotManagerRoles)]
    [ProducesResponseType(typeof(ApiResponse<ManagerLotPolicyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Publish(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<ManagerLotPolicyDto>.Ok(
            await Sender.Send(new PublishLotPolicyCommand(GetLotCaller(), lotId), cancellationToken),
            ParkingPolicyMessages.Published));

    /// <summary>
    /// Drops the lot's own policy; the lot uses the SPACEIN default again.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the manager view.</returns>
    [HttpDelete]
    [Authorize(Roles = LotManagerRoles)]
    [ProducesResponseType(typeof(ApiResponse<ManagerLotPolicyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetToDefault(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<ManagerLotPolicyDto>.Ok(
            await Sender.Send(new ResetLotPolicyToDefaultCommand(GetLotCaller(), lotId), cancellationToken),
            ParkingPolicyMessages.ResetToDefault));

    /// <summary>
    /// Throws away the lot's draft.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>200 with the manager view.</returns>
    [HttpDelete("draft")]
    [Authorize(Roles = LotManagerRoles)]
    [ProducesResponseType(typeof(ApiResponse<ManagerLotPolicyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> DiscardDraft(Guid lotId, CancellationToken cancellationToken) =>
        Ok(ApiResponse<ManagerLotPolicyDto>.Ok(
            await Sender.Send(new DiscardLotPolicyDraftCommand(GetLotCaller(), lotId), cancellationToken),
            ParkingPolicyMessages.DraftDiscarded));
}
