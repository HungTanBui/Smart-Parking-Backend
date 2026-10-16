using MediatR;
using SmartParking.Identity.Application.Interfaces.Auth;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Logout;

public class LogoutHandler : IRequestHandler<LogoutCommand>
{
    private readonly IUserSessionService _userSessionService;

    public LogoutHandler(IUserSessionService userSessionService)
    {
        _userSessionService = userSessionService;
    }

    public async Task Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        await _userSessionService.RevokeSessionAsync(request.UserId, cancellationToken);
    }
}
