using SmartParking.Identity.Application.Features.Auth.Commands.Logout;
using SmartParking.Identity.Application.Interfaces.Auth;

namespace SmartParking.Identity.Tests.UnitTests.Application.Auth;

public class LogoutHandlerTests
{
    private readonly Mock<IUserSessionService> _sessionMock = new();
    private readonly LogoutHandler _handler;

    public LogoutHandlerTests()
    {
        _handler = new LogoutHandler(_sessionMock.Object);
    }

    [Fact]
    public async Task Handle_ShouldRevokeSession()
    {
        var userId = Guid.NewGuid();
        var command = new LogoutCommand(userId);

        await _handler.Handle(command, CancellationToken.None);

        _sessionMock.Verify(s => s.RevokeSessionAsync(userId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
