namespace SmartParking.Identity.Application.Interfaces.Auth;

public interface IVerificationCodeService
{
    Task SaveVerificationCodeAsync(string email, string code, TimeSpan expiry, CancellationToken cancellationToken = default);
    Task<bool> ValidateAndConsumeCodeAsync(string email, string code, CancellationToken cancellationToken = default);
    Task<bool> ValidateCodeAsync(string email, string code, CancellationToken cancellationToken = default);
}
