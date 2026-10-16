using MediatR;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Application.Features.Auth.Commands.Login;

public class LoginHandler : IRequestHandler<LoginCommand, LoginResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IAuthTokenIssuer _authTokenIssuer;

    public LoginHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IAuthTokenIssuer authTokenIssuer)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _authTokenIssuer = authTokenIssuer;
    }

    public async Task<LoginResult> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var user = await _userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user == null)
        {
            throw new InvalidOperationException(AuthMessages.InvalidCredentials);
        }

        // Account created via Google has no password yet
        if (!user.HasPassword)
        {
            throw new InvalidOperationException(AuthMessages.PasswordNotSet);
        }

        var isPasswordValid = _passwordHasher.Verify(request.Password, user.Password!);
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

        return await _authTokenIssuer.IssueAsync(user, request.IpAddress, request.DeviceInfo, cancellationToken);
    }
}
