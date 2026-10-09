using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Login;

public class LoginHandler : IRequestHandler<LoginCommand, LoginResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtProvider _jwtProvider;

    public LoginHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IJwtProvider jwtProvider)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _jwtProvider = jwtProvider;
    }

    public async Task<LoginResult> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user == null)
        {
            throw new InvalidOperationException(AuthMessages.InvalidCredentials);
        }

        var isPasswordValid = _passwordHasher.Verify(request.Password, user.Password);
        if (!isPasswordValid)
        {
            throw new InvalidOperationException(AuthMessages.InvalidCredentials);
        }

        if (!user.Status)
        {
            throw new InvalidOperationException(AuthMessages.AccountDeactivated);
        }

        if (!user.IsEmailVerified)
        {
            throw new InvalidOperationException(AuthMessages.EmailNotVerified);
        }

        var roleName = user.Role?.RoleName ?? Roles.User;
        var accessToken = _jwtProvider.Generate(user, roleName);
        var refreshToken = _jwtProvider.GenerateRefreshToken();

        user.UpdateRefreshToken(refreshToken, DateTime.UtcNow.AddDays(7));
        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        return new LoginResult(
            AccessToken: accessToken,
            RefreshToken: refreshToken,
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
