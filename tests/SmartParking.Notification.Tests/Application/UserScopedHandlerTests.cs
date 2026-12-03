using SmartParking.Notification.Application.Common;
using SmartParking.Notification.Application.Features.Notifications.Commands.MarkAllNotificationsRead;
using SmartParking.Notification.Application.Features.Notifications.Commands.MarkNotificationRead;
using SmartParking.Notification.Application.Features.Notifications.Commands.SendNotification;
using SmartParking.Notification.Application.Features.Notifications.Queries.GetNotifications;
using SmartParking.Notification.Application.Features.Notifications.Queries.GetUnreadCount;
using SmartParking.Notification.Application.Features.Preferences;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;

namespace SmartParking.Notification.Tests.Application;

/// <summary>
/// User A must never read or change user B's notifications; plus validator rules for Send.
/// </summary>
public class UserScopedHandlerTests
{
    private readonly FakeNotificationRepository _repo = new();
    private readonly Guid _alice = Guid.NewGuid();
    private readonly Guid _bob = Guid.NewGuid();

    private UserNotification Add(Guid userId, string key)
    {
        var n = UserNotification.Create(userId, NotificationCategory.Booking, "t", "b", null, null, key, EmailDeliveryStatus.NotRequested, DateTime.UtcNow);
        _repo.Rows.Add(n);
        return n;
    }

    [Fact]
    public async Task MarkRead_WhenNotificationBelongsToOtherUser_ShouldThrowNotFoundAndChangeNothing()
    {
        // Arrange
        var bobs = Add(_bob, "k1");
        var handler = new MarkNotificationReadCommandHandler(_repo, _repo, TimeProvider.System);

        // Act
        var act = () => handler.Handle(new MarkNotificationReadCommand(_alice, bobs.Id), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>();
        bobs.IsRead.Should().BeFalse();
    }

    [Fact]
    public async Task MarkRead_OwnNotification_ShouldMarkRead()
    {
        // Arrange
        var mine = Add(_alice, "k1");
        var handler = new MarkNotificationReadCommandHandler(_repo, _repo, TimeProvider.System);

        // Act
        var dto = await handler.Handle(new MarkNotificationReadCommand(_alice, mine.Id), CancellationToken.None);

        // Assert
        dto.IsRead.Should().BeTrue();
        mine.ReadAt.Should().NotBeNull();
    }

    [Fact]
    public async Task MarkAllRead_ShouldOnlyTouchCallersRows()
    {
        // Arrange
        Add(_alice, "k1");
        Add(_alice, "k2");
        var bobs = Add(_bob, "k1");

        // Act
        await new MarkAllNotificationsReadCommandHandler(_repo, TimeProvider.System)
            .Handle(new MarkAllNotificationsReadCommand(_alice), CancellationToken.None);

        // Assert
        (await new GetUnreadCountQueryHandler(_repo).Handle(new GetUnreadCountQuery(_alice), CancellationToken.None)).Count.Should().Be(0);
        bobs.IsRead.Should().BeFalse();
        (await new GetUnreadCountQueryHandler(_repo).Handle(new GetUnreadCountQuery(_bob), CancellationToken.None)).Count.Should().Be(1);
    }

    [Fact]
    public async Task GetNotifications_ShouldReturnOnlyOwnAndClampPageSize()
    {
        // Arrange
        Add(_alice, "k1");
        Add(_bob, "k2");

        // Act
        var page = await new GetNotificationsQueryHandler(_repo)
            .Handle(new GetNotificationsQuery(_alice, false, 0, 500), CancellationToken.None);

        // Assert
        page.Items.Should().ContainSingle();
        page.TotalCount.Should().Be(1);
        page.Page.Should().Be(1);
        page.PageSize.Should().Be(GetNotificationsQueryHandler.MaxPageSize);
    }

    [Fact]
    public async Task GetNotifications_WhenPageIsHuge_ShouldClampInsteadOfOverflowing()
    {
        // Arrange
        Add(_alice, "k1");

        // Act
        var page = await new GetNotificationsQueryHandler(_repo)
            .Handle(new GetNotificationsQuery(_alice, false, int.MaxValue, 50), CancellationToken.None);

        // Assert
        page.Page.Should().Be(GetNotificationsQueryHandler.MaxPage);
        page.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Preferences_DefaultOnThenUpdate_ShouldPersistChoice()
    {
        // Arrange
        var handlers = new PreferenceHandlers(_repo, _repo, TimeProvider.System);

        // Act
        var before = await handlers.Handle(new GetPreferencesQuery(_alice), CancellationToken.None);
        await handlers.Handle(new UpdatePreferencesCommand(_alice, false), CancellationToken.None);
        await handlers.Handle(new UpdatePreferencesCommand(_alice, false), CancellationToken.None);
        var after = await handlers.Handle(new GetPreferencesQuery(_alice), CancellationToken.None);

        // Assert
        before.EmailEnabled.Should().BeTrue();
        after.EmailEnabled.Should().BeFalse();
        _repo.Preferences.Should().ContainSingle();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("/reservations/123", true)]
    [InlineData("/profile?tab=notifications", true)]
    [InlineData("//evil.example", false)]
    [InlineData("/\\evil.example", false)]
    [InlineData("https://evil.example", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("reservations", false)]
    public void IsSafeRelativeLink_ShouldAcceptOnlyInAppPaths(string? link, bool expected) =>
        SendNotificationCommandValidator.IsSafeRelativeLink(link).Should().Be(expected);

    [Theory]
    [InlineData("Booking", true)]
    [InlineData("session", true)]
    [InlineData("Shift", true)]
    [InlineData("shift", true)]
    [InlineData("Marketing", false)]
    [InlineData("1", false)]
    [InlineData(null, false)]
    public void BeKnownCategory_ShouldAcceptOnlyNames(string? category, bool expected) =>
        SendNotificationCommandValidator.BeKnownCategory(category).Should().Be(expected);

    [Fact]
    public void Validator_WhenCategoryIsInvalid_ShouldFailWithShiftIncluded()
    {
        var result = new SendNotificationCommandValidator().Validate(
            new SendNotificationCommand(Guid.NewGuid().ToString(), "Marketing", "t", "b", null, null, "k", false));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e =>
            e.PropertyName == "Category" &&
            e.ErrorMessage == "category phải là Booking, Payment, Session hoặc Shift.");
    }

    [Fact]
    public void Validator_WhenCategoryIsShift_ShouldPass()
    {
        var result = new SendNotificationCommandValidator().Validate(
            new SendNotificationCommand(Guid.NewGuid().ToString(), "Shift", "t", "b", "/staff/shifts", null, "k", false));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validator_WhenUserIdIsNotGuid_ShouldFail()
    {
        var result = new SendNotificationCommandValidator().Validate(
            new SendNotificationCommand("not-a-guid", "Booking", "t", "b", null, null, "k", false));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "UserId");
    }
}
