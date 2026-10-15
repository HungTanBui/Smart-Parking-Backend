using FluentAssertions;
using SmartParking.Identity.Application.Common.Helpers;
using Xunit;

namespace SmartParking.Identity.Tests.UnitTests.Application.Common;

public class EmailMaskerTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("invalid-email", "invalid-email")]
    [InlineData("a@domain.com", "*@domain.com")]
    [InlineData("ab@domain.com", "a*@domain.com")]
    [InlineData("abc@domain.com", "a*c@domain.com")]
    [InlineData("john.doe@example.com", "j******e@example.com")]
    public void Mask_ShouldReturnExpectedMaskedEmail(string? input, string expected)
    {
        // Act
        var result = EmailMasker.Mask(input);

        // Assert
        result.Should().Be(expected);
    }
}
