using FluentAssertions;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Application;

/// <summary>
/// Tests for <see cref="NotificationMessage"/>.
/// </summary>
public class NotificationMessageTests
{
    /// <summary>
    /// Verifies the notification record keeps its user and email flag.
    /// </summary>
    [Fact]
    public void NotificationMessage_KeepsUserAndEmailFlag()
    {
        var userId = Guid.NewGuid();
        var msg = new NotificationMessage(userId, "Booking", "Title", "Body", "/bookings/1", "1", "dedup-1", true);

        msg.UserId.Should().Be(userId);
        msg.SendEmail.Should().BeTrue();
    }
}
