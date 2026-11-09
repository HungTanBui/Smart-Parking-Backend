namespace SmartParking.Payment.Infrastructure.Configuration;

/// <summary>
/// Cấu hình máy chủ gửi email SMTP (Gmail, SendGrid,...).
/// </summary>
public class MailSettings
{
    public const string SectionName = "MailSettings";

    public string SmtpServer { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public string SenderName { get; set; } = "Smart Parking System";
    public string SenderEmail { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool EnableSsl { get; set; } = true;
}

