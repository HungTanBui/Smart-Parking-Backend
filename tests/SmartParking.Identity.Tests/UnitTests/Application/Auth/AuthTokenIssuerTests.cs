using SmartParking.Identity.Application.Common.Services;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class AuthTokenIssuerTests
{
    private readonly Mock<IJwtProvider> _jwtProviderMock = new();
    private readonly Mock<IUserSessionService> _sessionServiceMock = new();
    private readonly AuthTokenIssuer _issuer;

    public AuthTokenIssuerTests()
    {
        _issuer = new AuthTokenIssuer(_jwtProviderMock.Object, _sessionServiceMock.Object);
    }

    [Fact]
    public async Task IssueAsync_ShouldUseConfiguredLifetimes_ForSessionRefreshTokenAndExpiresIn()
    {
        // Arrange
        var user = User.Create("lifetime@gmail.com", "hashed", "Lifetime User", null, Roles.UserId);
        var sessionId = Guid.NewGuid();
        _jwtProviderMock.SetupGet(j => j.AccessTokenLifetime).Returns(TimeSpan.FromMinutes(60));
        _jwtProviderMock.SetupGet(j => j.RefreshTokenLifetime).Returns(TimeSpan.FromDays(7));
        _jwtProviderMock.Setup(j => j.GenerateRefreshToken()).Returns("refresh_token");
        _jwtProviderMock.Setup(j => j.Generate(user, Roles.User, sessionId)).Returns("access_token");
        _sessionServiceMock
            .Setup(s => s.CreateSessionAsync(user.UserId, "127.0.0.1", "Chrome", "refresh_token",
                TimeSpan.FromMinutes(60), TimeSpan.FromDays(7), It.IsAny<CancellationToken>()))
            .ReturnsAsync(sessionId);

        // Act
        var result = await _issuer.IssueAsync(user, "127.0.0.1", "Chrome");

        // Assert
        result.AccessToken.Should().Be("access_token");
        result.RefreshToken.Should().Be("refresh_token");
        result.ExpiresIn.Should().Be(3600);
        _sessionServiceMock.Verify(s => s.CreateSessionAsync(user.UserId, "127.0.0.1", "Chrome", "refresh_token",
            TimeSpan.FromMinutes(60), TimeSpan.FromDays(7), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task IssueAsync_WhenConfigurationChanges_ExpiresInFollowsIt()
    {
        // Arrange
        var user = User.Create("short@gmail.com", "hashed", "Short User", null, Roles.UserId);
        _jwtProviderMock.SetupGet(j => j.AccessTokenLifetime).Returns(TimeSpan.FromMinutes(15));
        _jwtProviderMock.SetupGet(j => j.RefreshTokenLifetime).Returns(TimeSpan.FromDays(1));
        _jwtProviderMock.Setup(j => j.GenerateRefreshToken()).Returns("refresh_token");
        _jwtProviderMock.Setup(j => j.Generate(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<Guid?>())).Returns("access_token");
        _sessionServiceMock
            .Setup(s => s.CreateSessionAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string>(),
                It.IsAny<TimeSpan>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Guid.NewGuid());

        // Act
        var result = await _issuer.IssueAsync(user, null, null);

        // Assert
        result.ExpiresIn.Should().Be(900);
        _sessionServiceMock.Verify(s => s.CreateSessionAsync(user.UserId, null, null, "refresh_token",
            TimeSpan.FromMinutes(15), TimeSpan.FromDays(1), It.IsAny<CancellationToken>()), Times.Once);
    }
}
