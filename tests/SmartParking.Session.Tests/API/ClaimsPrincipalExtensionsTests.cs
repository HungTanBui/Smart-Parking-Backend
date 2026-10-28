using System.Security.Claims;
using FluentAssertions;
using SmartParking.Session.API.Extensions;
using Xunit;

namespace SmartParking.Session.Tests.API;

/// <summary>
/// Unit tests for <see cref="ClaimsPrincipalExtensions"/>.
/// </summary>
public class ClaimsPrincipalExtensionsTests
{
    [Fact]
    public void GetUserId_FromNameIdentifier_ReturnsGuid()
    {
        var id = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, id.ToString())
        }));

        principal.GetUserId().Should().Be(id);
    }

    [Fact]
    public void GetUserId_FromSubClaim_ReturnsGuid()
    {
        var id = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("sub", id.ToString())
        }));

        principal.GetUserId().Should().Be(id);
    }

    [Fact]
    public void GetUserId_FromUserIdClaim_ReturnsGuid()
    {
        var id = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("userId", id.ToString())
        }));

        principal.GetUserId().Should().Be(id);
    }

    [Fact]
    public void GetUserId_WhenInvalidOrMissing_ReturnsNull()
    {
        var principalInvalid = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "not-a-guid")
        }));
        principalInvalid.GetUserId().Should().BeNull();

        var principalEmpty = new ClaimsPrincipal(new ClaimsIdentity());
        principalEmpty.GetUserId().Should().BeNull();
    }

    [Fact]
    public void GetUserName_FromMultipleFallbackClaims_ReturnsName()
    {
        var principalName = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, "Alice")
        }));
        principalName.GetUserName().Should().Be("Alice");

        var principalCustom = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("name", "Bob")
        }));
        principalCustom.GetUserName().Should().Be("Bob");

        var principalGiven = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.GivenName, "Charlie")
        }));
        principalGiven.GetUserName().Should().Be("Charlie");

        var principalEmpty = new ClaimsPrincipal(new ClaimsIdentity());
        principalEmpty.GetUserName().Should().BeNull();
    }

    [Fact]
    public void GetUserRole_FromRoleAndFallbackClaims_ReturnsRole()
    {
        var principalRole = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "Staff")
        }));
        principalRole.GetUserRole().Should().Be("Staff");

        var principalCustom = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("role", "Manager")
        }));
        principalCustom.GetUserRole().Should().Be("Manager");

        var principalEmpty = new ClaimsPrincipal(new ClaimsIdentity());
        principalEmpty.GetUserRole().Should().BeNull();
    }
}
