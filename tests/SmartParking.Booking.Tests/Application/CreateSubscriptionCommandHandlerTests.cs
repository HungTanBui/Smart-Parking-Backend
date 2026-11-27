using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Tests for <see cref="CreateSubscriptionCommandHandler"/> option defaults.
/// </summary>
public class CreateSubscriptionCommandHandlerTests
{
    private static readonly DateTime FixedStart = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Verifies <see cref="CreateSubscriptionCommandHandler"/> defaults <c>BookingOptions</c> to requiring
    /// policy consent when the options are omitted, so an unaccepted policy is rejected.
    /// </summary>
    /// <returns>The completed test.</returns>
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
            NullLogger<CreateSubscriptionCommandHandler>.Instance,
            options: null);

        Func<Task> act = () => handler.Handle(
            new CreateSubscriptionCommand(Guid.NewGuid(), Guid.NewGuid(), "Random", null, "51A-12345", "car4", FixedStart, 1),
            CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_POLICY_NOT_ACCEPTED);
    }
}
