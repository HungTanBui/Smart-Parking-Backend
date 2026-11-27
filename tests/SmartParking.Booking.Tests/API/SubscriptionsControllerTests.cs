using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Booking.API.Controllers;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CancelSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.RenewSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetMySubscriptions;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionById;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionQuote;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Booking.Tests.API;

/// <summary>
/// Tests for <see cref="SubscriptionsController"/> request dispatching and response wrapping.
/// </summary>
public class SubscriptionsControllerTests
{
    private static readonly DateTime FixedStart = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Builds a controller whose principal carries the supplied user and role claims.
    /// </summary>
    /// <param name="sender">The MediatR sender used by the controller.</param>
    /// <param name="userId">The authenticated user identifier.</param>
    /// <param name="role">The role assigned to the caller.</param>
    /// <returns>The prepared controller.</returns>
    private static SubscriptionsController CreateController(ISender sender, Guid userId, string role = "User")
    {
        var controller = new SubscriptionsController(sender);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Role, role)
        };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
            }
        };
        return controller;
    }

    /// <summary>
    /// Creates a pending random-plan subscription for response assertions.
    /// </summary>
    /// <param name="userId">The subscription owner.</param>
    /// <returns>The pending subscription.</returns>
    private static MonthlySubscription CreatePendingSubscription(Guid userId) =>
        MonthlySubscription.CreatePending(
            userId,
            Guid.NewGuid(),
            "Lot A",
            SubscriptionPlanType.Random,
            null,
            null,
            null,
            null,
            "51A-12345",
            "car4",
            FixedStart,
            1,
            500_000,
            15).Subscription;

    /// <summary>
    /// Verifies that all <see cref="SubscriptionsController"/> endpoints dispatch the expected MediatR requests and wrap responses.
    /// </summary>
    [Fact]
    public async Task SubscriptionsController_AllEndpoints_DispatchExpectedRequests()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var sender = new Mock<ISender>();
        var subDto = SubscriptionDto.FromEntity(CreatePendingSubscription(userId));
        var orderDto = subDto.Orders!.First();
        var quoteDto = new SubscriptionQuoteDto(lotId, "Random", FixedStart, FixedStart.AddMonths(1), 1, 500_000, 500_000, 10);
        var paged = new PagedResult<SubscriptionDto>([subDto], 1, 10, 1);

        sender.Setup(s => s.Send(It.IsAny<GetSubscriptionQuoteQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(quoteDto);
        sender.Setup(s => s.Send(It.IsAny<CreateSubscriptionCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(subDto);
        sender.Setup(s => s.Send(It.IsAny<GetMySubscriptionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(paged);
        sender.Setup(s => s.Send(It.IsAny<GetSubscriptionByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(subDto);
        sender.Setup(s => s.Send(It.IsAny<RenewSubscriptionCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(orderDto);
        sender.Setup(s => s.Send(It.IsAny<ConfirmSubscriptionOrderCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(subDto);
        sender.Setup(s => s.Send(It.IsAny<CancelSubscriptionCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(subDto);

        var controller = CreateController(sender.Object, userId);

        (await controller.GetQuote(lotId, "Random", FixedStart, 1, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>().Which.Value.As<ApiResponse<SubscriptionQuoteDto>>().Data.Should().Be(quoteDto);
        (await controller.GetQuote(lotId))
            .Should().BeOfType<OkObjectResult>();

        var createResult = await controller.CreateSubscription(
            new CreateSubscriptionRequest(lotId, "Random", null, "51A-12345", "car4", FixedStart, 1),
            CancellationToken.None) as ObjectResult;
        createResult!.StatusCode.Should().Be(StatusCodes.Status201Created);

        (await controller.GetMySubscriptions(1, 10, null, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>().Which.Value.As<ApiResponse<PagedResult<SubscriptionDto>>>().Data.Should().Be(paged);

        (await controller.GetSubscriptionById(subId, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>().Which.Value.As<ApiResponse<SubscriptionDto>>().Data.Should().Be(subDto);

        var renewResult = await controller.RenewSubscription(subId, new RenewSubscriptionRequest(2), CancellationToken.None) as ObjectResult;
        renewResult!.StatusCode.Should().Be(StatusCodes.Status201Created);

        (await controller.ConfirmOrderPayment(orderId, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>();

        (await controller.CancelSubscription(subId, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>();
    }
}
