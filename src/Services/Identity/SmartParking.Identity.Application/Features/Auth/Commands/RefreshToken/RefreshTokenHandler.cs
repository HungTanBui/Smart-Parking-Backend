using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.RefreshToken;

public class RefreshTokenHandler : IRequestHandler<RefreshTokenCommand, LoginResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionService _userSessionService;
    private readonly IAuthTokenIssuer _authTokenIssuer;

    public RefreshTokenHandler(
        IUserRepository userRepository,
        IUserSessionService userSessionService,
        IAuthTokenIssuer authTokenIssuer)
    {
        _userRepository = userRepository;
        _userSessionService = userSessionService;
        _authTokenIssuer = authTokenIssuer;
    }

    public async Task<LoginResult> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        // Resolve user ID purely from active Redis refresh token store
        var userId = await _userSessionService.GetUserIdByRefreshTokenAsync(request.RefreshToken, cancellationToken);
        if (!userId.HasValue)
        {
            throw new InvalidOperationException("Refresh token is invalid or expired.");
        }

        var user = await _userRepository.GetByIdAsync(userId.Value, cancellationToken);
        if (user == null)
        {
            throw new InvalidOperationException(AuthMessages.UserNotFound);
        }

        if (!user.Status)
        {
            throw new InvalidOperationException(AuthMessages.AccountDeactivated);
        }

        // Rotate session and refresh token in Redis
        return await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
    }
}
