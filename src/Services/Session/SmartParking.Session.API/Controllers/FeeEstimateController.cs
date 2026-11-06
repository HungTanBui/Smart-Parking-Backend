using System.Globalization;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Session.API.Controllers.Base;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Features.Sessions.Queries.GetFeeEstimate;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Session.API.Controllers;

/// <summary>
/// Public fee quotes computed exactly like check-out, for Navi and the customer pages.
/// Kept out of <see cref="SessionsController"/>, whose actions all require a signed-in user.
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/v1/sessions")]
public class FeeEstimateController : ApiControllerBase
{
    public FeeEstimateController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Estimates the fee for a planned stay at a lot, at the normal price.
    /// </summary>
    /// <param name="lotId">The parking lot ID.</param>
    /// <param name="entryTime">Planned entry time, ISO 8601 (UTC when no offset is given).</param>
    /// <param name="exitTime">Planned exit time, ISO 8601 (UTC when no offset is given).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The fee in VND, its breakdown and the tariff used.</returns>
    [HttpGet("fee-estimate")]
    [ProducesResponseType(typeof(ApiResponse<FeeEstimateDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetFeeEstimate(
        [FromQuery] Guid? lotId,
        [FromQuery] string? entryTime,
        [FromQuery] string? exitTime,
        CancellationToken cancellationToken = default)
    {
        var entryUtc = ParseUtc(entryTime, FeeEstimateMessages.EntryTimeInvalid);
        var exitUtc = ParseUtc(exitTime, FeeEstimateMessages.ExitTimeInvalid);

        var result = await Sender.Send(
            new GetFeeEstimateQuery(lotId ?? Guid.Empty, entryUtc, exitUtc),
            cancellationToken);

        return Ok(ApiResponse<FeeEstimateDto>.Ok(result, FeeEstimateMessages.Success));
    }

    /// <summary>
    /// Parses an ISO 8601 time; a value without offset is taken as UTC so the result never depends on the server's time zone.
    /// An unencoded "+07:00" arrives as " 07:00" (a '+' in a query string means a space), so that form is accepted too.
    /// </summary>
    /// <param name="value">The query value.</param>
    /// <param name="error">Message when the value is missing or invalid.</param>
    /// <returns>The time in UTC.</returns>
    /// <exception cref="BadRequestException">The value is missing or not a valid time (400, VALIDATION_ERROR).</exception>
    public static DateTime ParseUtc(string? value, string error)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) ||
            (!TryParseTime(text, out var parsed) && !TryParseTime(text.Replace(' ', '+'), out parsed)))
        {
            throw new BadRequestException(error, CommonErrorCodes.ValidationError);
        }

        return parsed.UtcDateTime;
    }

    private static bool TryParseTime(string text, out DateTimeOffset parsed) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out parsed);
}
