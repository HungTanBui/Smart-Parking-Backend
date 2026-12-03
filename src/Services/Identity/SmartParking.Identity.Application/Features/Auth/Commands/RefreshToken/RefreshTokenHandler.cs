using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.RefreshToken;

/// <summary>
/// Handler refreshing access tokens and rotating refresh tokens via Redis session store.
/// </summary>
public class RefreshTokenHandler : IRequestHandler<RefreshTokenCommand, LoginResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionService _userSessionService;
    private readonly IAuthTokenIssuer _authTokenIssuer;

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshTokenHandler"/> class with user repository, session service, and token issuer.
    /// </summary>
    /// <param name="userRepository">Repository for user data lookup.</param>
    /// <param name="userSessionService">Service managing distributed sessions and refresh tokens in Redis.</param>
    /// <param name="authTokenIssuer">Service issuing new JWT tokens.</param>
    public RefreshTokenHandler(
        IUserRepository userRepository,
        IUserSessionService userSessionService,
        IAuthTokenIssuer authTokenIssuer)
    {
        _userRepository = userRepository;
        _userSessionService = userSessionService;
        _authTokenIssuer = authTokenIssuer;
    }

    /// <summary>
    /// Handles token refreshing by validating the current refresh token against Redis, checking user status, and rotating tokens.
    /// </summary>
    /// <param name="request">The refresh token command containing existing token and client telemetry.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A login result containing newly issued JWT and refresh tokens.</returns>
    public async Task<LoginResult> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        // Resolve user ID purely from active Redis refresh token store
        var userId = await _userSessionService.GetUserIdByRefreshTokenAsync(request.RefreshToken, cancellationToken);
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(ErrorCodes.RefreshTokenInvalid, ErrorCodes.MSG_REFRESH_TOKEN_INVALID);
        }

        var user = await _userRepository.GetByIdAsync(userId.Value, cancellationToken);
        if (user == null)
        {
            throw new NotFoundException(ErrorCodes.UserNotFound, ErrorCodes.MSG_USER_NOT_FOUND);
        }

        if (!user.Status)
        {
            throw new ForbiddenException(ErrorCodes.AccountDeactivated, ErrorCodes.MSG_ACCOUNT_DEACTIVATED);
        }

        // Rotate session and refresh token in Redis
        return await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
    }
}
