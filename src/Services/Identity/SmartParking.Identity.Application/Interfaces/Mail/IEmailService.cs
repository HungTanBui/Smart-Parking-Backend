namespace SmartParking.Identity.Application.Interfaces.Mail;

public interface IEmailService
{
    Task SendVerificationEmailAsync(string toEmail, string fullName, string verificationCode, CancellationToken cancellationToken = default);
    Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetCode, CancellationToken cancellationToken = default);
}
