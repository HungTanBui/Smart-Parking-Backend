using MediatR;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Identity.API.DTOs;
using SmartParking.Identity.API.Models;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Features.Auth.Commands.Register;
using SmartParking.Identity.Application.Features.Auth.Commands.ResendCode;
using SmartParking.Identity.Application.Features.Auth.Commands.VerifyEmail;

namespace SmartParking.Identity.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly ISender _sender;

    public AuthController(ISender sender)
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
    /// Authenticate a user and receive JWT access token.
    /// </summary>
    [HttpPost("login")]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var command = new LoginCommand(request.Email, request.Password);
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
                result.User.Role
            )
        );

        return Ok(ApiResponse<LoginResponse>.Ok(response, AuthMessages.LoginSuccess));
    }
}
