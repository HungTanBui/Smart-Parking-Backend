using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Infrastructure.Common;
using SmartParking.Payment.Infrastructure.Configuration;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Dịch vụ gửi email thông báo và mã OTP đặt lại mã PIN ví qua SMTP MailKit.
/// Hỗ trợ Dev Mode ghi log nổi bật khi chưa cấu hình tài khoản gửi thực tế.
/// </summary>
public class WalletEmailService : IWalletEmailService
{
    private readonly MailSettings _mailSettings;
    private readonly ILogger<WalletEmailService> _logger;

    public WalletEmailService(IOptions<MailSettings> mailSettings, ILogger<WalletEmailService> logger)
    {
        _mailSettings = mailSettings.Value;
        _logger = logger;
    }

    public async Task SendPinResetOtpEmailAsync(string toEmail, string fullName, string otpCode, CancellationToken cancellationToken = default)
    {
        var subject = $"{otpCode} là mã OTP đặt lại mã PIN ví Smart Parking";

        // Kiểm tra chế độ Dev Mode (khi chưa cấu hình SMTP thực tế)
        if (IsPlaceholderCredentials(_mailSettings.SenderEmail, _mailSettings.Password))
        {
            _logger.LogWarning(
                "\n========================================================================================\n" +
                "[SMTP NOTICE - DEV MODE] Email credentials chưa được cấu hình đầy đủ trong MailSettings!\n" +
                "  Hành động: Đặt lại mã PIN ví (Forgot Wallet PIN)\n" +
                "  Người nhận: {Email} ({FullName})\n" +
                "  >>> MÃ OTP XÁC THỰC LÀ: [{OtpCode}] (Hiệu lực: 10 phút) <<<\n" +
                "========================================================================================",
                toEmail, fullName, otpCode);
            return;
        }

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_mailSettings.SenderName, _mailSettings.SenderEmail));
            message.To.Add(new MailboxAddress(fullName, toEmail));
            message.Subject = subject;

            var bodyBuilder = new BodyBuilder
            {
                TextBody = $"Xin chào {fullName},\n\nMã OTP xác thực để đặt lại mã PIN ví Smart Parking của bạn là: {otpCode}\n\nMã này có hiệu lực trong 10 phút. Tuyệt đối không chia sẻ mã này cho bất kỳ ai.",
                HtmlBody = $@"
                    <div style='font-family: Arial, sans-serif; max-width: 600px; margin: 0 auto; padding: 20px; border: 1px solid #e0e0e0; border-radius: 8px;'>
                        <h2 style='color: #2b6cb0; text-align: center;'>Smart Parking - Đặt lại mã PIN ví</h2>
                        <p>Xin chào <strong>{fullName}</strong>,</p>
                        <p>Chúng tôi nhận được yêu cầu đặt lại mã PIN bảo mật cho ví thanh toán của bạn.</p>
                        <div style='text-align: center; margin: 30px 0;'>
                            <span style='font-size: 32px; font-weight: bold; letter-spacing: 6px; color: #e53e3e; background-color: #fff5f5; padding: 12px 24px; border: 1px dashed #feb2b2; border-radius: 6px;'>{otpCode}</span>
                        </div>
                        <p style='color: #718096; font-size: 14px;'>Mã OTP này có hiệu lực trong vòng <strong>10 phút</strong>. Để bảo vệ tài sản ví của bạn, tuyệt đối không cung cấp mã này cho người khác kể cả nhân viên hỗ trợ.</p>
                        <hr style='border: none; border-top: 1px solid #edf2f7; margin: 20px 0;' />
                        <p style='color: #a0aec0; font-size: 12px; text-align: center;'>Smart Parking System &copy; {DateTime.UtcNow.Year}</p>
                    </div>"
            };

            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 15000;
            client.CheckCertificateRevocation = false;
            client.ServerCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => sslPolicyErrors == System.Net.Security.SslPolicyErrors.None;

            var secureOption = _mailSettings.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;
            await client.ConnectReliablyAsync(_mailSettings.SmtpServer, _mailSettings.Port, secureOption, cancellationToken);
            var cleanEmail = _mailSettings.SenderEmail?.Trim() ?? string.Empty;
            var cleanPassword = _mailSettings.Password?.Replace(" ", "").Trim() ?? string.Empty;
            await client.AuthenticateAsync(cleanEmail, cleanPassword, cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("Đã gửi email OTP đặt lại mã PIN ví thành công tới {Email}", toEmail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gửi email OTP đặt lại mã PIN ví tới {Email}", toEmail);
            // Không rethrow làm gián đoạn request, nhưng ghi log lỗi chi tiết
        }
    }

    public async Task SendLowBalanceAlertEmailAsync(string toEmail, string fullName, decimal currentBalance, decimal threshold, CancellationToken cancellationToken = default)
    {
        var subject = $"[Cảnh báo] Số dư ví Smart Parking của bạn đang ở mức thấp ({currentBalance:N0} đ)";

        if (IsPlaceholderCredentials(_mailSettings.SenderEmail, _mailSettings.Password))
        {
            _logger.LogWarning(
                "\n========================================================================================\n" +
                "[SMTP NOTICE - DEV MODE] Cảnh báo số dư ví thấp:\n" +
                "  Người nhận: {Email} ({FullName})\n" +
                "  Số dư hiện tại: {CurrentBalance:N0} VND (Ngưỡng cảnh báo: {Threshold:N0} VND)\n" +
                "========================================================================================",
                toEmail, fullName, currentBalance, threshold);
            return;
        }

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_mailSettings.SenderName, _mailSettings.SenderEmail));
            message.To.Add(new MailboxAddress(fullName, toEmail));
            message.Subject = subject;

            var bodyBuilder = new BodyBuilder
            {
                TextBody = $"Xin chào {fullName},\n\nSố dư ví Smart Parking của bạn hiện tại là {currentBalance:N0} VND, thấp hơn ngưỡng cài đặt ({threshold:N0} VND).\nVui lòng nạp thêm tiền để không bị gián đoạn các giao dịch thanh toán gửi xe.",
                HtmlBody = $@"
                    <div style='font-family: Arial, sans-serif; max-width: 600px; margin: 0 auto; padding: 20px; border: 1px solid #e0e0e0; border-radius: 8px;'>
                        <h2 style='color: #c53030; text-align: center;'>Cảnh báo số dư ví thấp</h2>
                        <p>Xin chào <strong>{fullName}</strong>,</p>
                        <p>Số dư ví Smart Parking của bạn hiện tại là <strong>{currentBalance:N0} VND</strong>, đã xuống dưới mức ngưỡng bạn đã cài đặt ({threshold:N0} VND).</p>
                        <div style='background-color: #fffaf0; border-left: 4px solid #dd6b20; padding: 12px; margin: 20px 0;'>
                            <p style='margin: 0; color: #7b341e;'>Vui lòng nạp thêm tiền vào ví để đảm bảo các dịch vụ đặt trước chỗ đỗ xe và thanh toán tự động không bị gián đoạn.</p>
                        </div>
                        <hr style='border: none; border-top: 1px solid #edf2f7; margin: 20px 0;' />
                        <p style='color: #a0aec0; font-size: 12px; text-align: center;'>Smart Parking System &copy; {DateTime.UtcNow.Year}</p>
                    </div>"
            };

            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 15000;
            client.CheckCertificateRevocation = false;
            client.ServerCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => sslPolicyErrors == System.Net.Security.SslPolicyErrors.None;

            var secureOption = _mailSettings.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;
            await client.ConnectReliablyAsync(_mailSettings.SmtpServer, _mailSettings.Port, secureOption, cancellationToken);
            var cleanEmail = _mailSettings.SenderEmail?.Trim() ?? string.Empty;
            var cleanPassword = _mailSettings.Password?.Replace(" ", "").Trim() ?? string.Empty;
            await client.AuthenticateAsync(cleanEmail, cleanPassword, cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("Đã gửi email cảnh báo số dư thấp tới {Email}", toEmail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gửi email cảnh báo số dư thấp tới {Email}", toEmail);
        }
    }

    private static bool IsPlaceholderCredentials(string? sender, string? password)
    {
        return string.IsNullOrWhiteSpace(sender) ||
               string.IsNullOrWhiteSpace(password) ||
               sender.Contains("example.com", StringComparison.OrdinalIgnoreCase) ||
               sender.Contains("your_email", StringComparison.OrdinalIgnoreCase);
    }
}

