using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Infrastructure.Authentication;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class JwtProviderTests
{
    private readonly JwtProvider _jwtProvider;
    private readonly JwtSettings _settings;

    public JwtProviderTests()
    {
        _settings = new JwtSettings
        {
            Secret = "SuperSecretKeyForSmartParkingSystem_MakeItAtLeast32BytesLong!",
            Issuer = "SmartParking.Identity",
            Audience = "SmartParking.Client",
            ExpiryMinutes = 60,
            RefreshTokenExpiryDays = 7
        };

        var options = Options.Create(_settings);
        _jwtProvider = new JwtProvider(options);
    }

    [Fact]
    public void Lifetimes_ShouldComeFromSettings()
    {
        // Act & Assert
        _jwtProvider.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(60));
        _jwtProvider.RefreshTokenLifetime.Should().Be(TimeSpan.FromDays(7));
    }

    [Fact]
    public void Generate_TokenExpiry_ShouldMatchAccessTokenLifetime()
    {
        // Arrange
        var user = User.Create("exp@gmail.com", "pass", "Exp User", null, Roles.UserId);

        // Act
        var token = new JwtSecurityTokenHandler().ReadJwtToken(_jwtProvider.Generate(user, Roles.User, Guid.NewGuid()));

        // Assert
        (token.ValidTo - DateTime.UtcNow).Should().BeCloseTo(_jwtProvider.AccessTokenLifetime, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void Generate_WithValidUserAndSession_ShouldContainExpectedClaims()
    {
        // Arrange
        var user = User.Create("jwtuser@gmail.com", "pass", "JWT User", null, Roles.UserId);
        var sessionId = Guid.NewGuid();

        // Act
        var tokenString = _jwtProvider.Generate(user, Roles.User, sessionId);

        // Assert
        tokenString.Should().NotBeNullOrWhiteSpace();

        var handler = new JwtSecurityTokenHandler();
        var token = handler.ReadJwtToken(tokenString);

        token.Issuer.Should().Be(_settings.Issuer);
        token.Audiences.Should().Contain(_settings.Audience);
        token.Claims.First(c => c.Type == JwtRegisteredClaimNames.Sub).Value.Should().Be(user.UserId.ToString());
        token.Claims.First(c => c.Type == JwtRegisteredClaimNames.Email).Value.Should().Be(user.Email);
        token.Claims.First(c => c.Type == "fullName").Value.Should().Be(user.FullName);
        token.Claims.First(c => c.Type == JwtRegisteredClaimNames.Sid).Value.Should().Be(sessionId.ToString());
        token.Claims.First(c => c.Type == ClaimTypes.Role).Value.Should().Be(Roles.User);
    }

    [Fact]
    public void Generate_WithoutSessionId_ShouldNotIncludeSidClaim()
    {
        var user = User.Create("jwtuser2@gmail.com", "pass", "JWT User 2", null, Roles.UserId);

        var tokenString = _jwtProvider.Generate(user, Roles.User, null);

        var handler = new JwtSecurityTokenHandler();
        var token = handler.ReadJwtToken(tokenString);

        token.Claims.Any(c => c.Type == JwtRegisteredClaimNames.Sid).Should().BeFalse();
    }

    [Fact]
    public void GenerateRefreshToken_ShouldReturnRandomBase64String()
    {
        var refreshToken1 = _jwtProvider.GenerateRefreshToken();
        var refreshToken2 = _jwtProvider.GenerateRefreshToken();

        refreshToken1.Should().NotBeNullOrWhiteSpace();
        refreshToken2.Should().NotBeNullOrWhiteSpace();
        refreshToken1.Should().NotBe(refreshToken2);
    }
}
