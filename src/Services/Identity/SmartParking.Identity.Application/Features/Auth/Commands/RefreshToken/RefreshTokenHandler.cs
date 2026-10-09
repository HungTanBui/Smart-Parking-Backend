using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.RefreshToken;

public class RefreshTokenHandler : IRequestHandler<RefreshTokenCommand, LoginResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IJwtProvider _jwtProvider;
    private readonly IUserSessionService _userSessionService;

    public RefreshTokenHandler(
        IUserRepository userRepository,
        IJwtProvider jwtProvider,
        IUserSessionService userSessionService)
    {
        _userRepository = userRepository;
        _jwtProvider = jwtProvider;
        _userSessionService = userSessionService;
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

        var roleName = user.Role?.RoleName ?? Roles.User;
        var newRefreshToken = _jwtProvider.GenerateRefreshToken();

        // Rotate session and refresh token in Redis
        var sessionId = await _userSessionService.CreateSessionAsync(
            user.UserId,
            request.IpAddress,
            request.DeviceInfo,
            newRefreshToken,
            TimeSpan.FromMinutes(1440),
            TimeSpan.FromDays(7),
            cancellationToken);

        var newAccessToken = _jwtProvider.Generate(user, roleName, sessionId);

        return new LoginResult(
            AccessToken: newAccessToken,
            RefreshToken: newRefreshToken,
            TokenType: "Bearer",
            ExpiresIn: 86400,
            User: new UserDto(
                UserId: user.UserId,
                Email: user.Email,
                FullName: user.FullName,
                Role: roleName
            )
        );
    }
}
