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
}
