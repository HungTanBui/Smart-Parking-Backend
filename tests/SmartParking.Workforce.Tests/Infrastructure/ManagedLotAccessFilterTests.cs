using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using SmartParking.Workforce.API.Authorization;
using SmartParking.Workforce.Application.Common.Security;

namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>
/// The lot-ownership filter on its own: which requests it checks, which it lets through, and how it finds the caller.
/// </summary>
public class ManagedLotAccessFilterTests
{
    private readonly FakeParkingLotGateway _lots = new();

    /// <summary>
    /// Runs the filter on a request and tells whether the action ran.
    /// </summary>
    /// <param name="path">The request path.</param>
    /// <param name="lotId">The lotId route value; none when null.</param>
    /// <param name="claims">The caller's claims.</param>
    /// <returns>Whether the action ran, and the short-circuit result if it did not.</returns>
    private async Task<(bool Ran, IActionResult? Result)> RunAsync(string path, object? lotId, params Claim[] claims)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
        http.Request.Path = path;
        var route = new RouteData();
        if (lotId != null)
        {
            route.Values["lotId"] = lotId;
        }

        var context = new ActionExecutingContext(
            new ActionContext(http, route, new ActionDescriptor()), [], new Dictionary<string, object?>(), new object());
        var ran = false;
        await new ManagedLotAccessFilter(new LotAccess(_lots)).OnActionExecutionAsync(context, () =>
        {
            ran = true;
            return Task.FromResult(new ActionExecutedContext(context, [], new object()));
        });
        return (ran, context.Result);
    }

    [Theory]
    [InlineData("/api/v1/staff/shifts", "00000000-0000-0000-0000-000000000001")] // not a manager route
    [InlineData("/api/v1/manager/parking-lots", null)] // no lot in the route
    [InlineData("/api/v1/manager/parking-lots/x/shifts", "not-a-guid")] // lot id is not a GUID
    public async Task RequestsWithoutALotToCheck_GoThrough(string path, string? lotId)
    {
        var (ran, result) = await RunAsync(path, lotId);

        ran.Should().BeTrue();
        result.Should().BeNull();
    }

    [Fact]
    public async Task TheOwner_FoundByTheSubClaim_GoesThrough()
    {
        var owner = Guid.NewGuid();
        var lot = _lots.AddLot(owner);

        var (ran, _) = await RunAsync($"/api/v1/manager/parking-lots/{lot.Id}/shifts", lot.Id.ToString(),
            new Claim(JwtRegisteredClaimNames.Sub, owner.ToString()));

        ran.Should().BeTrue();
    }

    [Fact]
    public async Task SomeoneElse_OrACallerWithoutAnId_Gets404()
    {
        var lot = _lots.AddLot(Guid.NewGuid());
        var path = $"/api/v1/manager/parking-lots/{lot.Id}/shifts";

        var (otherRan, otherResult) = await RunAsync(path, lot.Id.ToString(), new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()));
        var (anonRan, anonResult) = await RunAsync(path, lot.Id.ToString());

        otherRan.Should().BeFalse();
        otherResult.Should().BeOfType<NotFoundObjectResult>();
        anonRan.Should().BeFalse();
        anonResult.Should().BeOfType<NotFoundObjectResult>();
    }
}
