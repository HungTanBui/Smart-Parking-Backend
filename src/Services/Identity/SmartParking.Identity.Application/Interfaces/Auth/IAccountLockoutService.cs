namespace SmartParking.Identity.Application.Interfaces.Auth;

/// <summary>
/// Service for managing account lockout after repeated failed login attempts to protect against brute-force attacks.
/// </summary>
public interface IAccountLockoutService
{
    /// <summary>
    /// Checks whether the account associated with the email is currently locked out.
    /// </summary>
    /// <param name="email">The user email to check.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if the account is locked out; otherwise false.</returns>
    Task<bool> IsLockedOutAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a failed login attempt for the given email.
    /// If failed attempts reach the threshold, the account is temporarily locked.
    /// </summary>
    /// <param name="email">The user email.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if the account is now locked out; otherwise false.</returns>
    Task<bool> RecordFailedAttemptAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resets the failed login attempts counter for the given email upon successful login.
    /// </summary>
    /// <param name="email">The user email.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task ResetFailedAttemptsAsync(string email, CancellationToken cancellationToken = default);
}
