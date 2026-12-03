using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionById;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Tests for <see cref="GetSubscriptionByIdQueryHandler"/> ownership rules.
/// </summary>
public class GetSubscriptionByIdQueryHandlerTests
{
    private static readonly DateTime FixedStart = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Creates a pending random-plan subscription for ownership assertions.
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
    /// Verifies <see cref="GetSubscriptionByIdQueryHandler"/> returns owned subscriptions and rejects missing or foreign ones.
    /// </summary>
    /// <returns>The completed test.</returns>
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
}
