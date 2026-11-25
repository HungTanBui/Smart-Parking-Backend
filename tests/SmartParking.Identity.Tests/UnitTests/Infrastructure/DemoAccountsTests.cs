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

    /// <summary>
    /// Demo data is on by default in Development, off elsewhere, and an explicit setting always wins.
    /// </summary>
    /// <param name="configured">The demo flag setting.</param>
    /// <param name="isDevelopment">Whether the host runs in Development.</param>
    /// <param name="expected">The expected result.</param>
    [Theory]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    [InlineData("false", true, false)]
    [InlineData("true", false, true)]
    public void IsEnabled_DefaultsToOnInDevelopmentAndTheSettingWins(string? configured, bool isDevelopment, bool expected)
    {
        DemoAccounts.IsEnabled(configured, isDevelopment).Should().Be(expected);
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

    /// <summary>
    /// The lot B accounts are the team logins with their fixed local passwords.
    /// </summary>
    [Fact]
    public void LotBAccounts_HaveTheTeamLoginsWithFixedPasswords()
    {
        DemoAccounts.OutdoorManager.Email.Should().Be("manager2@gmail.com");
        DemoAccounts.OutdoorManager.Password.Should().Be("manager123");
        DemoAccounts.OutdoorStaff.Select(s => s.Email).Should().Equal("staff3@gmail.com", "staff4@gmail.com");
        DemoAccounts.OutdoorStaff.Should().OnlyContain(s => s.Password == "staff123");
    }

    /// <summary>
    /// The lot C accounts have no password of their own and use the shared one.
    /// </summary>
    [Fact]
    public void LotCAccounts_StillUseTheSharedPassword()
    {
        DemoAccounts.Manager.Password.Should().BeNull();
        DemoAccounts.Staff.Should().OnlyContain(s => s.Password == null);
    }

    [Fact]
    public void FourLots_EachHaveManagerAndPrimaryStaff_AndUseSharedPasswordForLotsACD()
    {
        DemoAccounts.Managers.Should().HaveCount(4);
        DemoAccounts.Managers.Select(m => m.UserId).Should().OnlyHaveUniqueItems();
        DemoAccounts.AllStaff.Select(s => s.UserId).Should().OnlyHaveUniqueItems();

        DemoAccounts.MultiFloorManager.Email.Should().Be("manager.a@spacein.local");
        DemoAccounts.MultiFloorManager.Password.Should().BeNull();
        DemoAccounts.MultiFloorStaff.Email.Should().Be("staff.a@spacein.local");
        DemoAccounts.MultiFloorStaff.Password.Should().BeNull();

        DemoAccounts.DiagonalManager.Email.Should().Be("manager.d@spacein.local");
        DemoAccounts.DiagonalManager.Password.Should().BeNull();
        DemoAccounts.DiagonalStaff.Email.Should().Be("staff.d@spacein.local");
        DemoAccounts.DiagonalStaff.Password.Should().BeNull();
    }

    [Fact]
    public void EveryDemoAccount_ShouldPassLoginEmailValidation()
    {
        var validator = new LoginCommandValidator();
        var all = DemoAccounts.Managers.Concat(DemoAccounts.AllStaff);

        foreach (var account in all)
        {
            validator.TestValidate(new LoginCommand(account.Email, "Any#Pass1"))
                .ShouldNotHaveValidationErrorFor(x => x.Email);
        }
    }
}
