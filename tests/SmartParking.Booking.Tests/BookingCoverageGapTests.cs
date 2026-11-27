using System.Security.Claims;
using FluentAssertions;
using MassTransit;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Booking.API.Controllers;
using SmartParking.Booking.API.Middlewares;
using SmartParking.Booking.Application.Common;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.Common.Services;
using SmartParking.Booking.Application.Common.Time;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CancelSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.RenewSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetMySubscriptions;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionById;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionQuote;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;
using SmartParking.Booking.Infrastructure.Messaging;
using SmartParking.Shared.Contracts.Events.Booking;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Booking.Tests;

/// <summary>
/// Targeted unit tests covering remaining line and branch gaps across Booking layers.
/// </summary>
public class BookingCoverageGapTests
{
    private static readonly DateTime FixedStart = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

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

    private static MonthlySubscription CreatePendingSubscription(Guid userId, DateTime? start = null, int holdMinutes = 15) =>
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
            start ?? FixedStart,
            1,
            500_000,
            holdMinutes).Subscription;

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

    /// <summary>
    /// Verifies that <see cref="ExceptionHandlingMiddleware"/> logs when error logging is enabled.
    /// </summary>
    [Fact]
    public async Task ExceptionHandlingMiddleware_WhenErrorLoggingEnabled_LogsError()
    {
        var loggerMock = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        loggerMock.Setup(l => l.IsEnabled(LogLevel.Error)).Returns(true);
        var middleware = new ExceptionHandlingMiddleware(loggerMock.Object);
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context, _ => throw new InvalidOperationException("Boom"));

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        loggerMock.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that <see cref="PaymentEvidenceVerifier.VerifyCompletedPayment"/> rejects mismatched transaction IDs.
    /// </summary>
    [Fact]
    public void PaymentEvidenceVerifier_WhenTransactionIdMismatches_ThrowsBusinessRuleException()
    {
        var payment = new PaymentStatusInfo("Completed", 50_000, DateTime.UtcNow, Guid.NewGuid(), "BookingDeposit");

        Action act = () => PaymentEvidenceVerifier.VerifyCompletedPayment(
            payment,
            50_000,
            "BookingDeposit",
            expectedPaymentTransactionId: Guid.NewGuid());

        act.Should().Throw<BusinessRuleException>()
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_PAYMENT_NOT_COMPLETED);
    }

    /// <summary>
    /// Verifies all vehicle compatibility, manual/auto-assign rules, and priority branches in <see cref="SlotBookingEligibility"/>.
    /// </summary>
    [Fact]
    public void SlotBookingEligibility_AllCompatibilityAndPriorityBranches_BehaveAsExpected()
    {
        SlotBookingEligibility.IsEvVehicle(null).Should().BeFalse();
        SlotBookingEligibility.IsEvVehicle("   ").Should().BeFalse();
        SlotBookingEligibility.IsEvVehicle("ev").Should().BeTrue();
        SlotBookingEligibility.IsEvVehicle("hybrid").Should().BeTrue();

        SlotBookingEligibility.IsHandicapVehicle(null).Should().BeFalse();
        SlotBookingEligibility.IsHandicapVehicle("  ").Should().BeFalse();
        SlotBookingEligibility.IsHandicapVehicle("handicap").Should().BeTrue();
        SlotBookingEligibility.IsHandicapVehicle("disabled").Should().BeTrue();
        SlotBookingEligibility.IsHandicapVehicle("accessible").Should().BeTrue();
        SlotBookingEligibility.IsHandicapVehicle("car4").Should().BeFalse();

        SlotBookingEligibility.IsCompatibleForManualSelection(null, "car4").Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForManualSelection("subscription", "car4", isMonthly: true).Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForManualSelection("subscription_only", "car4", isMonthly: false).Should().BeFalse();
        SlotBookingEligibility.IsCompatibleForManualSelection("electric", "ev").Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForManualSelection("accessible", "disabled").Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForManualSelection("disabled", "car4").Should().BeFalse();

        SlotBookingEligibility.IsCompatibleForAutoAssign(null, "car4").Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForAutoAssign("vip", null).Should().BeFalse();
        SlotBookingEligibility.IsCompatibleForAutoAssign("vip", "car4").Should().BeFalse();
        SlotBookingEligibility.IsCompatibleForAutoAssign("vip", "vip").Should().BeTrue();

        SlotBookingEligibility.AutoAssignPriority(null, "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("ev", "ev").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("electric", "ev").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("standard", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("car", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("car4", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("car4to7", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("vip", "ev").Should().Be(2);

        SlotBookingEligibility.AutoAssignPriority(null, "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("standard", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("car", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("car4", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("car4to7", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("vip", "car4").Should().Be(1);
    }

    /// <summary>
    /// Verifies null, whitespace, and case handling in <see cref="SlotCompatibility"/>.
    /// </summary>
    [Fact]
    public void SlotCompatibility_HandlesNullWhitespaceAndEngineTypes()
    {
        SlotCompatibility.IsEvSlot(null).Should().BeFalse();
        SlotCompatibility.IsEvSlot(" EV ").Should().BeTrue();
        SlotCompatibility.CanUseEvSlot(null).Should().BeFalse();
        SlotCompatibility.CanUseEvSlot("   ").Should().BeFalse();
        SlotCompatibility.CanUseEvSlot("hybrid").Should().BeTrue();
        SlotCompatibility.CanUseEvSlot("gas/oil").Should().BeFalse();
        SlotCompatibility.IsCompatible(null, null).Should().BeTrue();
        SlotCompatibility.IsCompatible("EV", null).Should().BeFalse();
    }

    /// <summary>
    /// Verifies UTC conversion for UTC, Local, and Unspecified <see cref="DateTimeKind"/> values.
    /// </summary>
    [Fact]
    public void ReservationTime_ToUtc_HandlesAllDateTimeKinds()
    {
        var utc = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var local = utc.ToLocalTime();
        var unspecified = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Unspecified);

        ReservationTime.ToUtc(utc).Should().Be(utc);
        ReservationTime.ToUtc(local).Should().Be(local.ToUniversalTime());
        var convertedUnspecified = ReservationTime.ToUtc(unspecified);
        convertedUnspecified.Kind.Should().Be(DateTimeKind.Utc);
        convertedUnspecified.Should().Be(utc);
    }

    /// <summary>
    /// Verifies <see cref="GetMyReservationsQueryHandler"/> normalizes <c>"all"</c> status to <c>null</c> and <c>"pending"</c> to <c>"pending"</c>.
    /// </summary>
    [Fact]
    public async Task GetMyReservationsQueryHandler_NormalizesAllAndPendingStatuses()
    {
        var userId = Guid.NewGuid();
        var repo = new Mock<IReservationRepository>();
        repo.Setup(r => r.GetHistoryPagedByUserAsync(userId, It.IsAny<string?>(), null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Array.Empty<Reservation>(), 0));

        var handler = new GetMyReservationsQueryHandler(repo.Object);

        await handler.Handle(new GetMyReservationsQuery(userId, 1, 10, "all", null), CancellationToken.None);
        await handler.Handle(new GetMyReservationsQuery(userId, 1, 10, "pending", null), CancellationToken.None);

        repo.Verify(r => r.GetHistoryPagedByUserAsync(userId, null, null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.GetHistoryPagedByUserAsync(userId, "pending", null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies <see cref="CreateSubscriptionCommandHandler"/> defaults <c>BookingOptions</c> when omitted.
    /// </summary>
    [Fact]
    public async Task CreateSubscriptionCommandHandler_WithNullOptions_DefaultsToRequirePolicyConsent()
    {
        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        var resRepo = new Mock<IReservationRepository>();
        var parking = new Mock<IParkingSlotGateway>();
        var uow = new Mock<IUnitOfWork>();
        parking.Setup(p => p.HasAcceptedLotPolicyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var handler = new CreateSubscriptionCommandHandler(
            subRepo.Object,
            resRepo.Object,
            parking.Object,
            uow.Object,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<CreateSubscriptionCommandHandler>.Instance,
            options: null);

        Func<Task> act = () => handler.Handle(
            new CreateSubscriptionCommand(Guid.NewGuid(), Guid.NewGuid(), "Random", null, "51A-12345", "car4", FixedStart, 1),
            CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_POLICY_NOT_ACCEPTED);
    }

    /// <summary>
    /// Verifies <see cref="GetSubscriptionByIdQueryHandler"/> returns owned subscriptions and rejects missing or foreign ones.
    /// </summary>
    [Fact]
    public async Task GetSubscriptionByIdQueryHandler_HandlesOwnedMissingAndForeignSubscriptions()
    {
        var ownerId = Guid.NewGuid();
        var sub = CreatePendingSubscription(ownerId);
        var repo = new Mock<IMonthlySubscriptionRepository>();
        repo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);

        var handler = new GetSubscriptionByIdQueryHandler(repo.Object);

        var dto = await handler.Handle(new GetSubscriptionByIdQuery(sub.Id, ownerId), CancellationToken.None);
        dto.Id.Should().Be(sub.Id);

        Func<Task> actNotFound = () => handler.Handle(new GetSubscriptionByIdQuery(Guid.NewGuid(), ownerId), CancellationToken.None);
        await actNotFound.Should().ThrowAsync<NotFoundException>();

        Func<Task> actWrongOwner = () => handler.Handle(new GetSubscriptionByIdQuery(sub.Id, Guid.NewGuid()), CancellationToken.None);
        await actWrongOwner.Should().ThrowAsync<NotFoundException>();
    }

    /// <summary>
    /// Verifies the default interface implementation of <see cref="IVehicleOwnershipClient.GetEngineTypeByPlateAsync"/> returns <c>null</c>.
    /// </summary>
    [Fact]
    public async Task IVehicleOwnershipClient_DefaultGetEngineTypeByPlateAsync_ReturnsNull()
    {
        IVehicleOwnershipClient client = new MinimalVehicleOwnershipClient();
        (await client.GetEngineTypeByPlateAsync("51A-12345")).Should().BeNull();
    }

    /// <summary>
    /// Verifies <see cref="MonthlySubscription.IsHoldExpired"/> across pending-before-expiry, pending-expired, and active states.
    /// </summary>
    [Fact]
    public void MonthlySubscription_IsHoldExpired_EvaluatesStatusAndHoldDeadline()
    {
        var sub = CreatePendingSubscription(Guid.NewGuid(), FixedStart, holdMinutes: 15);
        sub.IsHoldExpired(sub.HoldExpiresAt.AddSeconds(-1)).Should().BeFalse();
        sub.IsHoldExpired(sub.HoldExpiresAt).Should().BeTrue();

        sub.Activate(FixedStart);
        sub.IsHoldExpired(DateTime.MaxValue).Should().BeFalse();
    }

    /// <summary>
    /// Verifies <see cref="MassTransitBookingEventPublisher.RequestRefundAsync"/> publishes <see cref="ReservationRefundRequestedEvent"/>.
    /// </summary>
    [Fact]
    public async Task MassTransitBookingEventPublisher_RequestRefundAsync_PublishesEvent()
    {
        var publishEndpoint = new Mock<IPublishEndpoint>();
        var publisher = new MassTransitBookingEventPublisher(publishEndpoint.Object);
        var resId = Guid.NewGuid();

        await publisher.RequestRefundAsync(resId, 75, "User cancelled", CancellationToken.None);

        publishEndpoint.Verify(
            p => p.Publish(
                It.Is<ReservationRefundRequestedEvent>(e =>
                    e.ReservationId == resId && e.RefundPercent == 75 && e.Reason == "User cancelled"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private sealed class MinimalVehicleOwnershipClient : IVehicleOwnershipClient
    {
        public Task<bool> IsPlateOwnedByAsync(Guid userId, string plateNumber, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
