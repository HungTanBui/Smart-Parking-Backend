using FluentAssertions;
using SmartParking.Session.Application.Common.Interfaces;
using Xunit;

namespace SmartParking.Session.Tests.Application;

/// <summary>
/// Highlight markers in check-in/out notifications come only from the template.
/// </summary>
public class SessionNotificationsTests
{
    [Theory]
    [InlineData("G-A01", "**G-A01**")]
    [InlineData("A**<b>x</b>**", "**A<b>x</b>**")]
    [InlineData("*", "****")]
    public void Bold_ShouldWrapTheValue_AndDropStarsFromIt(string value, string expected)
    {
        SessionNotifications.Bold(value).Should().Be(expected);
    }

    [Fact]
    public void CheckedOut_ShouldFormatMoneyInVietnamese_WhateverTheHostCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        try
        {
            var session = SmartParking.Session.Domain.Entities.ParkingSession.CreateCheckIn(
                id: Guid.NewGuid(), parkingLotId: Guid.NewGuid(), slotId: Guid.NewGuid(), slotCode: "G-A01",
                entryLicensePlate: "51K-882.99", entryFullImagePath: "e.jpg", entryCroppedPlatePath: null,
                entryConfidence: 95.0, entryAutoAccepted: true, pricing: SmartParking.Session.Domain.ValueObjects.SessionPricingSnapshot.Default,
                ownerUserId: Guid.NewGuid(), entryTimeUtc: new DateTime(2026, 11, 6, 1, 0, 0, DateTimeKind.Utc));
            session.CompleteCheckOut("51K-882.99", null, null, 95.0,
                exitTimeUtc: new DateTime(2026, 11, 6, 3, 0, 0, DateTimeKind.Utc), overriddenFeeVnd: 1_000);

            var body = SessionNotifications.CheckedOut(session)!.Body;

            body.Should().Contain("**1.000 đ**").And.Contain("**10:00 06/11**");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }
}
