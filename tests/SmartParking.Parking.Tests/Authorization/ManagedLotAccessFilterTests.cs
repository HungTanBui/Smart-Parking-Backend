using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.Features.ParkingLots.Queries.IsLotManagedBy;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Authorization;

/// <summary>
/// Unit tests for <see cref="ManagedLotAccessFilter"/>.
/// </summary>
[Collection(ProcessWideStateCollection.Name)]
public class ManagedLotAccessFilterTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly ManagedLotAccessFilter _filter;

    /// <summary>
    /// Initializes test dependencies and filter under test.
    /// </summary>
    public ManagedLotAccessFilterTests()
    {
        _filter = new ManagedLotAccessFilter(_senderMock.Object);
    }

    /// <summary>
    /// Verifies that a denied attempt is audited once, throttled on an immediate retry, and audited again
    /// after the in-memory throttle map grows past its limit and is cleared.
    /// </summary>
    [Fact]
    public void ShouldAuditDenied_ThrottlesThenAuditsFirstKeyAgainAfterCacheClears()
    {
        var managerId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        ManagedLotAccessFilter.ShouldAuditDenied(managerId, lotId, now).Should().BeTrue();
        ManagedLotAccessFilter.ShouldAuditDenied(managerId, lotId, now.AddSeconds(30)).Should().BeFalse(
            "the same manager probing the same lot is throttled within one minute");

        for (var i = 0; i < 10_002; i++)
        {
            ManagedLotAccessFilter.ShouldAuditDenied(Guid.NewGuid(), lotId, now).Should().BeTrue();
        }

        ManagedLotAccessFilter.ShouldAuditDenied(managerId, lotId, now.AddSeconds(30)).Should().BeTrue(
            "clearing the throttle map lets the first key be audited again");
    }

    /// <summary>
    /// Helper to build an ActionExecutingContext with given path, route values, and optional user.
    /// </summary>
    private static (ActionExecutingContext Context, Func<bool> WasNextCalled, ActionExecutionDelegate Next) CreateFilterContext(
        string path,
        Dictionary<string, object?>? routeValues = null,
        ClaimsPrincipal? user = null)
    {
        var httpContext = new DefaultHttpContext
        {
            Request = { Path = path },
            User = user ?? new ClaimsPrincipal()
        };

        var routeData = new RouteData();
        if (routeValues != null)
        {
            foreach (var kvp in routeValues)
            {
                routeData.Values.Add(kvp.Key, kvp.Value);
            }
        }

        var actionContext = new ActionContext(httpContext, routeData, new ActionDescriptor());
        var context = new ActionExecutingContext(
            actionContext,
            new List<IFilterMetadata>(),
            new Dictionary<string, object?>(),
            new object());

        var nextCalled = false;
        ActionExecutionDelegate next = () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(actionContext, new List<IFilterMetadata>(), new object()));
        };

        return (context, () => nextCalled, next);
    }

    /// <summary>
    /// Tests that routes not matching the manager route prefix pass through without checking ownership.
    /// </summary>
    [Fact]
    public async Task OnActionExecutionAsync_NonManagerRoute_ShouldPassThrough()
    {
        // Arrange
        var (context, wasNextCalled, next) = CreateFilterContext("/api/v1/parking-lots/123/floors");

        // Act
        await _filter.OnActionExecutionAsync(context, next);

        // Assert
        wasNextCalled().Should().BeTrue();
        context.Result.Should().BeNull();
        _senderMock.Verify(s => s.Send(It.IsAny<IsLotManagedByQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Tests that manager routes without a lotId parameter pass through without checking ownership.
    /// </summary>
    [Fact]
    public async Task OnActionExecutionAsync_ManagerRouteWithoutLotId_ShouldPassThrough()
    {
        // Arrange
        var (context, wasNextCalled, next) = CreateFilterContext("/api/v1/manager/parking-lots");

        // Act
        await _filter.OnActionExecutionAsync(context, next);

        // Assert
        wasNextCalled().Should().BeTrue();
        context.Result.Should().BeNull();
    }

    /// <summary>
    /// Tests that when the calling manager owns the target lot, execution continues to the action.
    /// </summary>
    [Fact]
    public async Task OnActionExecutionAsync_WhenManagerOwnsLot_ShouldPassThrough()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, managerId.ToString()) };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));

        var routeValues = new Dictionary<string, object?> { ["lotId"] = lotId.ToString() };
        var (context, wasNextCalled, next) = CreateFilterContext("/api/v1/manager/parking-lots", routeValues, principal);

        _senderMock
            .Setup(s => s.Send(It.Is<IsLotManagedByQuery>(q => q.LotId == lotId && q.ManagerId == managerId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        await _filter.OnActionExecutionAsync(context, next);

        // Assert
        wasNextCalled().Should().BeTrue();
        context.Result.Should().BeNull();
    }

    /// <summary>
    /// Tests that when the calling manager does not own the target lot, 404 NotFound is returned.
    /// </summary>
    [Fact]
    public async Task OnActionExecutionAsync_WhenManagerDoesNotOwnLot_ShouldReturnNotFound()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, managerId.ToString()) };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));

        var routeValues = new Dictionary<string, object?> { ["lotId"] = lotId.ToString() };
        var (context, wasNextCalled, next) = CreateFilterContext("/api/v1/manager/parking-lots", routeValues, principal);

        _senderMock
            .Setup(s => s.Send(It.IsAny<IsLotManagedByQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        // Act
        await _filter.OnActionExecutionAsync(context, next);

        // Assert
        wasNextCalled().Should().BeFalse();
        var notFoundResult = Assert.IsType<NotFoundObjectResult>(context.Result);
        notFoundResult.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        var errorMessage = Assert.IsType<ErrorMessage>(notFoundResult.Value);
        errorMessage.Success.Should().BeFalse();
    }

    /// <summary>
    /// Tests that when the user identity is missing or invalid, 404 NotFound is returned.
    /// </summary>
    [Fact]
    public async Task OnActionExecutionAsync_WhenUserIdIsMissing_ShouldReturnNotFound()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var routeValues = new Dictionary<string, object?> { ["lotId"] = lotId.ToString() };
        var (context, wasNextCalled, next) = CreateFilterContext("/api/v1/manager/parking-lots", routeValues, user: null);

        // Act
        await _filter.OnActionExecutionAsync(context, next);

        // Assert
        wasNextCalled().Should().BeFalse();
        var notFoundResult = Assert.IsType<NotFoundObjectResult>(context.Result);
        notFoundResult.StatusCode.Should().Be(StatusCodes.Status404NotFound);
    }
}
