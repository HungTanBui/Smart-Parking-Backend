using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Dịch vụ gửi tin nhắn SMS chứa mã OTP đặt lại mã PIN ví.
/// Hiện tại chạy ở chế độ giả lập (Dev Mode) ghi log rõ ràng trong console và sẵn sàng tích hợp với SMS Brandname Gateway (SpeedSMS, eSMS, Twilio).
/// </summary>
public class WalletSmsService : IWalletSmsService
{
    private readonly ILogger<WalletSmsService> _logger;

    public WalletSmsService(ILogger<WalletSmsService> logger)
    {
        _logger = logger;
    }

    public Task SendPinResetOtpSmsAsync(string phoneNumber, string otpCode, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "\n========================================================================================\n" +
            "[SMS GATEWAY - NOTICE] Tin nhắn SMS chứa mã OTP đặt lại mã PIN ví:\n" +
            "  Đến số điện thoại: {PhoneNumber}\n" +
            "  Nội dung: [SmartParking] Ma OTP dat lai ma PIN vi cua ban la {OtpCode}. Hieu luc 10 phut.\n" +
            "  >>> MÃ OTP SMS LÀ: [{OtpCodeDisplay}] <<<\n" +
            "========================================================================================",
            phoneNumber, otpCode, otpCode);

        // Giả lập gửi SMS thành công qua gateway
        return Task.CompletedTask;
    }
}

