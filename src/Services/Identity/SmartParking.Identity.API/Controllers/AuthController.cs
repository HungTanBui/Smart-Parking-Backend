using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartParking.Identity.API.DTOs;
using SmartParking.Identity.API.Extensions;
using SmartParking.Identity.API.Models;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.GoogleLogin;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Features.Auth.Commands.Register;
using SmartParking.Identity.Application.Features.Auth.Commands.ResendCode;
using SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;
using SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin;

using SmartParking.Identity.API.Controllers.Base;

namespace SmartParking.Identity.API.Controllers;

[ApiController]
[Route("api/v1/auth")]
[Route("api/auth")]
public class AuthController : ApiControllerBase
{
    private readonly ISender _sender;

    public AuthController(ISender sender) : base(sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Register a new user account.
    /// </summary>
    [HttpPost("register")]
    [ProducesResponseType(typeof(ApiResponse<RegisterResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        var command = new RegisterUserCommand(
            request.Email,
            request.FullName,
            request.Password,
            request.ConfirmPassword
        );

        var result = await _sender.Send(command, cancellationToken);

        var response = new RegisterResponse(
            result.UserId,
            result.Email,
            result.FullName,
            result.Role,
            result.IsEmailVerified
        );

        return StatusCode(StatusCodes.Status201Created, ApiResponse<RegisterResponse>.Ok(
            response,
            AuthMessages.RegistrationSuccess));
    }

    /// <summary>
    /// Verify email with a 6-digit code.
    /// </summary>
    [HttpPost("verify-email")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest request, CancellationToken cancellationToken)
    {
        var command = new VerifyEmailCommand(request.Email, request.Code);
        await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse.SuccessResult(AuthMessages.VerificationSuccess));
    }

    /// <summary>
    /// Resend 6-digit verification code to email.
    /// </summary>
    [HttpPost("resend-code")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResendCode([FromBody] ResendCodeRequest request, CancellationToken cancellationToken)
    {
        var command = new ResendCodeCommand(request.Email);
        await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse.SuccessResult(AuthMessages.ResendCodeSuccess));
    }

    /// <summary>
    /// Request a 6-digit password reset OTP code sent to email.
    /// </summary>
    [HttpPost("forgot-password")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var command = new SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword.ForgotPasswordCommand(request.Email);
        await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse.SuccessResult("Mã xác thực đặt lại mật khẩu đã được gửi đến email của bạn."));
    }

    /// <summary>
    /// Verify 6-digit password reset OTP code.
    /// </summary>
    [HttpPost("verify-reset-code")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyResetCode([FromBody] VerifyResetCodeRequest request, CancellationToken cancellationToken)
    {
        var command = new SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode.VerifyResetCodeCommand(request.Email, request.Code);
        await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse.SuccessResult("Mã xác thực hợp lệ."));
    }

    /// <summary>
    /// Reset password using 6-digit OTP code.
    /// </summary>
    [HttpPost("reset-password")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var command = new SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword.ResetPasswordCommand(
            request.Email,
            request.Code,
            request.NewPassword,
            request.ConfirmPassword
        );
        await _sender.Send(command, cancellationToken);

        return Ok(ApiResponse.SuccessResult("Mật khẩu đã được đặt lại thành công. Bạn có thể đăng nhập bằng mật khẩu mới."));
    }

    /// <summary>
    /// Authenticate a user and receive JWT access token.
    /// </summary>
    [HttpPost("login")]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var clientIp = HttpContext.GetClientIpAddress();
        var deviceInfo = HttpContext.GetUserAgent();
        var command = new LoginCommand(request.Email, request.Password, clientIp, deviceInfo);
        var result = await _sender.Send(command, cancellationToken);

        var response = new LoginResponse(
            result.AccessToken,
            result.RefreshToken,
            result.TokenType,
            result.ExpiresIn,
            new UserResponse(
                result.User.UserId,
                result.User.Email,
                result.User.FullName,
                result.User.Role,
                result.User.AvatarUrl
            )
        );

        return Ok(ApiResponse<LoginResponse>.Ok(response, AuthMessages.LoginSuccess));
    }

    /// <summary>
    /// Sign in with a Google ID token (Google Identity Services) and receive the system's JWT access token.
    /// </summary>
    [HttpPost("google")]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GoogleLogin([FromBody] GoogleLoginRequest request, CancellationToken cancellationToken)
    {
        var clientIp = HttpContext.GetClientIpAddress();
        var deviceInfo = HttpContext.GetUserAgent();
        var command = new GoogleLoginCommand(request.IdToken, clientIp, deviceInfo);
        var result = await _sender.Send(command, cancellationToken);

        var response = new LoginResponse(
            result.AccessToken,
            result.RefreshToken,
            result.TokenType,
            result.ExpiresIn,
            new UserResponse(
                result.User.UserId,
                result.User.Email,
                result.User.FullName,
                result.User.Role,
                result.User.AvatarUrl
            )
        );

        return Ok(ApiResponse<LoginResponse>.Ok(response, AuthMessages.LoginSuccess));
    }

    /// <summary>
    /// Sign in with VNeID (OpenID Connect authorization code + PKCE) and receive the system's JWT access token.
    /// A citizen without an account first gets a ticket, then sets up an email verified by a mailed 6-digit code.
    /// </summary>
    /// <param name="request">Authorization code, PKCE verifier, redirect URI and nonce; or a ticket with an email and, optionally, the mailed code.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Tokens and the user when signed in, or the ticket state when an email still has to be set up or verified.</returns>
    [HttpPost("vneid")]
    [EnableRateLimiting(VneidRateLimit.Policy)]
    [ProducesResponseType(typeof(ApiResponse<VneidLoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> VneidLogin([FromBody] VneidLoginRequest request, CancellationToken cancellationToken)
    {
        var command = new VneidLoginCommand(
            request.Code, request.CodeVerifier, request.RedirectUri, request.Nonce, request.Ticket, request.Email, request.EmailCode,
            HttpContext.GetClientIpAddress(), HttpContext.GetUserAgent());
        var result = await _sender.Send(command, cancellationToken);

        if (result.Login == null)
        {
            return Ok(ApiResponse<VneidLoginResponse>.Ok(
                new VneidLoginResponse(true, result.EmailTicket, null, result.EmailCodeSent, result.TicketExpiresAt),
                result.EmailCodeSent ? AuthMessages.VneidEmailCodeSent : AuthMessages.VneidEmailRequired));
        }

        var login = result.Login;
        var response = new LoginResponse(
            login.AccessToken,
            login.RefreshToken,
            login.TokenType,
            login.ExpiresIn,
            new UserResponse(
                login.User.UserId,
                login.User.Email,
                login.User.FullName,
                login.User.Role,
                login.User.AvatarUrl
            )
        );

        return Ok(ApiResponse<VneidLoginResponse>.Ok(new VneidLoginResponse(false, null, response), AuthMessages.LoginSuccess));
    }

    /// <summary>
    /// Refresh an expired access token using a valid refresh token.
    /// </summary>
    [HttpPost("refresh-token")]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var clientIp = HttpContext.GetClientIpAddress();
        var deviceInfo = HttpContext.GetUserAgent();
        var command = new SmartParking.Identity.Application.Features.Auth.Commands.RefreshToken.RefreshTokenCommand(
            request.RefreshToken,
            clientIp,
            deviceInfo
        );
        var result = await _sender.Send(command, cancellationToken);

        var response = new LoginResponse(
            result.AccessToken,
            result.RefreshToken,
            result.TokenType,
            result.ExpiresIn,
            new UserResponse(
                result.User.UserId,
                result.User.Email,
                result.User.FullName,
                result.User.Role,
                result.User.AvatarUrl
            )
        );

        return Ok(ApiResponse<LoginResponse>.Ok(response, "Token refreshed successfully."));
    }

    /// <summary>
    /// Logout current session and revoke tokens.
    /// </summary>
    [Microsoft.AspNetCore.Authorization.Authorize]
    [HttpPost("logout")]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                       ?? User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;

        if (Guid.TryParse(userIdClaim, out var userId))
        {
            await _sender.Send(new SmartParking.Identity.Application.Features.Auth.Commands.Logout.LogoutCommand(userId), cancellationToken);
        }

        return Ok(ApiResponse.SuccessResult("Logout successful."));
    }
}
