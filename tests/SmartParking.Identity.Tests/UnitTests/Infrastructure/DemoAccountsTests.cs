using FluentValidation.TestHelper;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Shared.Contracts.Seed;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class DemoAccountsTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("yes", false)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    public void IsEnabled_ShouldBeOffUnlessExplicitlyTrue(string? configured, bool expected)
    {
        DemoAccounts.IsEnabled(configured).Should().Be(expected);
    }

    [Fact]
    public void IsEnabled_WithDevelopmentFlag_ShouldStillDefaultToOff()
    {
        DemoAccounts.IsEnabled(null, isDevelopment: true).Should().BeFalse();
        DemoAccounts.IsEnabled("true", isDevelopment: false).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolvePassword_WhenNotConfigured_ShouldReturnNull(string? configured)
    {
        DemoAccounts.ResolvePassword(configured).Should().BeNull();
    }

    [Fact]
    public void ResolvePassword_WhenConfigured_ShouldReturnIt()
    {
        DemoAccounts.ResolvePassword(" Configured#1 ").Should().Be("Configured#1");
    }

    [Fact]
    public void DemoAccount_ShouldNotCarryItsOwnPassword()
    {
        typeof(DemoAccount).GetProperty("Password").Should().BeNull();
    }

    [Fact]
    public void EveryDemoAccount_ShouldPassLoginEmailValidation()
    {
        var validator = new LoginCommandValidator();
        var all = new[] { DemoAccounts.Manager, DemoAccounts.OutdoorManager }
            .Concat(DemoAccounts.Staff)
            .Concat(DemoAccounts.OutdoorStaff);

        foreach (var account in all)
        {
            validator.TestValidate(new LoginCommand(account.Email, "Any#Pass1"))
                .ShouldNotHaveValidationErrorFor(x => x.Email);
        }
    }
}
