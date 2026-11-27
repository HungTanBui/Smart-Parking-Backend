using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SmartParking.ApiGateway;

namespace SmartParking.ApiGateway.Tests;

public class RateLimitPartitionKeysTests
{
    [Fact]
    public void SignedInUserWithNameIdentifierUsesUserKey()
    {
        var context = CreateContext([new Claim(ClaimTypes.NameIdentifier, "user-123")]);

        RateLimitPartitionKeys.ForGeneralPolicy(context).Should().Be("user:user-123");
    }

    [Fact]
    public void UserWithOnlySubjectClaimUsesSubjectAsUserKey()
    {
        var context = CreateContext([new Claim("sub", "subject-456")]);

        RateLimitPartitionKeys.ForGeneralPolicy(context).Should().Be("user:subject-456");
    }

    [Fact]
    public void NameIdentifierTakesPrecedenceWhenBothUserClaimsArePresent()
    {
        var context = CreateContext([
            new Claim(ClaimTypes.NameIdentifier, "name-id"),
            new Claim("sub", "subject-id")]);

        RateLimitPartitionKeys.ForGeneralPolicy(context).Should().Be("user:name-id");
    }

    [Fact]
    public void AnonymousRequestWithIpv4AddressUsesIpKey()
    {
        var context = CreateContext(remoteIpAddress: IPAddress.Parse("192.0.2.10"));

        RateLimitPartitionKeys.ForGeneralPolicy(context).Should().Be("ip:192.0.2.10");
    }

    [Fact]
    public void AnonymousRequestWithIpv6AddressUsesIpKey()
    {
        var context = CreateContext(remoteIpAddress: IPAddress.Parse("2001:db8::7"));

        RateLimitPartitionKeys.ForGeneralPolicy(context).Should().Be("ip:2001:db8::7");
    }

    [Fact]
    public void AnonymousRequestWithoutRemoteIpAddressUsesUnknownIpKey()
    {
        var context = CreateContext([]);

        RateLimitPartitionKeys.ForGeneralPolicy(context).Should().Be("ip:unknown");
    }

    [Fact]
    public void DifferentUsersFromTheSameIpGetDifferentKeys()
    {
        var address = IPAddress.Parse("192.0.2.10");
        var firstUserKey = RateLimitPartitionKeys.ForGeneralPolicy(CreateContext(
            [new Claim(ClaimTypes.NameIdentifier, "user-one")], address));
        var secondUserKey = RateLimitPartitionKeys.ForGeneralPolicy(CreateContext(
            [new Claim(ClaimTypes.NameIdentifier, "user-two")], address));

        firstUserKey.Should().Be("user:user-one");
        secondUserKey.Should().Be("user:user-two");
        firstUserKey.Should().NotBe(secondUserKey);
    }

    [Fact]
    public void SameUserFromDifferentIpsGetsTheSameKey()
    {
        var firstIpKey = RateLimitPartitionKeys.ForGeneralPolicy(CreateContext(
            [new Claim(ClaimTypes.NameIdentifier, "user-one")], IPAddress.Parse("192.0.2.10")));
        var secondIpKey = RateLimitPartitionKeys.ForGeneralPolicy(CreateContext(
            [new Claim(ClaimTypes.NameIdentifier, "user-one")], IPAddress.Parse("2001:db8::7")));

        firstIpKey.Should().Be("user:user-one");
        secondIpKey.Should().Be("user:user-one");
        firstIpKey.Should().Be(secondIpKey);
    }

    private static DefaultHttpContext CreateContext(Claim[]? claims = null, IPAddress? remoteIpAddress = null)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = remoteIpAddress;
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims ?? [], "Test"));
        return context;
    }
}
