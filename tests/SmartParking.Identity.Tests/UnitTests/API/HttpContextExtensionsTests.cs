using System.Net;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Http;
using SmartParking.Identity.API.Extensions;

namespace SmartParking.Identity.Tests.UnitTests.API;

public class HttpContextExtensionsTests
{
    [Fact]
    public void GetClientIpAddress_WhenForwardedHeaderPresent_ShouldIgnoreRawHeader()
    {
        // Forwarded headers are applied by UseForwardedHeaders for trusted proxies only; a raw header must not win.
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.195, 70.41.3.18";
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.0.0.5");

        var ip = context.GetClientIpAddress();

        ip.Should().Be("10.0.0.5");
    }

    [Fact]
    public void GetClientIpAddress_WhenForwardedHeaderWhitespace_ShouldFallbackToRemoteIp()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Forwarded-For"] = "   , 70.41.3.18";
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");

        var ip = context.GetClientIpAddress();

        ip.Should().Be("10.0.0.1");
    }

    [Fact]
    public void GetClientIpAddress_WhenNoHeaderAndNoRemoteIp_ShouldReturnUnknown()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = null;

        var ip = context.GetClientIpAddress();

        ip.Should().Be("Unknown");
    }

    [Fact]
    public void GetUserAgent_WhenHeaderPresent_ShouldReturnHeaderValue()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["User-Agent"] = "PostmanRuntime/7.32.3";

        var ua = context.GetUserAgent();

        ua.Should().Be("PostmanRuntime/7.32.3");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void GetUserAgent_WhenHeaderMissingOrEmpty_ShouldReturnUnknown(string? headerValue)
    {
        var context = new DefaultHttpContext();
        if (headerValue != null)
        {
            context.Request.Headers["User-Agent"] = headerValue;
        }

        var ua = context.GetUserAgent();

        ua.Should().Be("Unknown");
    }

    [Fact]
    public void GetUserId_WhenNameIdentifierClaimPresent_ShouldReturnGuid()
    {
        var expectedGuid = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, expectedGuid.ToString())
        }));

        var userId = principal.GetUserId();

        userId.Should().Be(expectedGuid);
    }

    [Fact]
    public void GetUserId_WhenJwtSubClaimPresent_ShouldReturnGuid()
    {
        var expectedGuid = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, expectedGuid.ToString())
        }));

        var userId = principal.GetUserId();

        userId.Should().Be(expectedGuid);
    }

    [Fact]
    public void GetUserId_WhenCustomSubClaimPresent_ShouldReturnGuid()
    {
        var expectedGuid = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("sub", expectedGuid.ToString())
        }));

        var userId = principal.GetUserId();

        userId.Should().Be(expectedGuid);
    }

    [Fact]
    public void GetUserId_WhenClaimValueIsInvalidGuid_ShouldReturnNull()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "not-a-guid")
        }));

        var userId = principal.GetUserId();

        userId.Should().BeNull();
    }
}
