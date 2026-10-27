using System.Collections.Concurrent;
using SmartParking.Identity.Application.Interfaces.Mail;

namespace SmartParking.Identity.Tests.Infrastructure;

/// <summary>
/// Captures OTP codes instead of sending mail. Handlers send mail fire-and-forget,
/// so tests wait for the code to show up.
/// </summary>
public class FakeEmailService : IEmailService
{
    private readonly ConcurrentDictionary<string, string> _verificationCodes = new();
    private readonly ConcurrentDictionary<string, string> _resetCodes = new();

    public Task SendVerificationEmailAsync(string toEmail, string fullName, string verificationCode, CancellationToken cancellationToken = default)
    {
        _verificationCodes[toEmail.ToLowerInvariant()] = verificationCode;
        return Task.CompletedTask;
    }

    public Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetCode, CancellationToken cancellationToken = default)
    {
        _resetCodes[toEmail.ToLowerInvariant()] = resetCode;
        return Task.CompletedTask;
    }

    public Task<string> WaitForVerificationCodeAsync(string email) => WaitForAsync(_verificationCodes, email);

    public Task<string> WaitForResetCodeAsync(string email) => WaitForAsync(_resetCodes, email);

    private static async Task<string> WaitForAsync(ConcurrentDictionary<string, string> store, string email)
    {
        var key = email.ToLowerInvariant();
        for (var i = 0; i < 100; i++)
        {
            if (store.TryRemove(key, out var code))
            {
                return code;
            }
            await Task.Delay(50);
        }

        throw new TimeoutException($"No OTP email captured for {email}.");
    }
}
