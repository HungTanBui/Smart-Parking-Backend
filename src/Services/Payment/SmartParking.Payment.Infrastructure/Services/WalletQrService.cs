using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Service sinh và giải mã mã QR tĩnh riêng của ví nội bộ SPACEIN (có chữ ký HMAC-SHA256).
/// </summary>
public class WalletQrService : IWalletQrService
{
    private const string DefaultSecretKey = "SpaceinWalletSecureQrKey2026@P2P";
    private readonly byte[] _secretBytes;
    private readonly ILogger<WalletQrService> _logger;

    public WalletQrService(IConfiguration configuration, ILogger<WalletQrService> logger)
    {
        _logger = logger;
        var secret = configuration["Wallet:QrSecret"] ?? DefaultSecretKey;
        _secretBytes = Encoding.UTF8.GetBytes(secret);
    }

    public string GenerateStaticQrPayload(Guid userId, Guid walletId)
    {
        var rawData = $"SPACEIN:WALLET:{userId}:{walletId}";
        var signature = ComputeSignature(rawData);
        return $"{rawData}:{signature}";
    }

    public DecodedWalletQrResult DecodeStaticQr(string qrData)
    {
        if (string.IsNullOrWhiteSpace(qrData))
        {
            return new DecodedWalletQrResult(false, null, null, "Dữ liệu mã QR trống.");
        }

        var trimmed = qrData.Trim();

        // 1. Chuẩn bảo mật chính thức: SPACEIN:WALLET:{userId}:{walletId}:{sig}
        if (trimmed.StartsWith("SPACEIN:WALLET:", StringComparison.OrdinalIgnoreCase))
        {
            var parts = trimmed.Split(':');
            if (parts.Length >= 5)
            {
                if (!Guid.TryParse(parts[2], out var userId) || !Guid.TryParse(parts[3], out var walletId))
                {
                    return new DecodedWalletQrResult(false, null, null, "Mã định danh trong QR không hợp lệ.");
                }

                var providedSig = parts[4];
                var expectedSig = ComputeSignature($"SPACEIN:WALLET:{userId}:{walletId}");

                if (!string.Equals(providedSig, expectedSig, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("Phát hiện mã QR bị làm giả chữ ký: UserId={UserId}, WalletId={WalletId}", userId, walletId);
                    return new DecodedWalletQrResult(false, null, null, "Mã QR đã bị thay đổi hoặc không hợp lệ.");
                }

                return new DecodedWalletQrResult(true, userId, walletId, null);
            }

            if (parts.Length == 3 && Guid.TryParse(parts[2], out var singleUserId))
            {
                return new DecodedWalletQrResult(true, singleUserId, null, null);
            }
        }

        // 2. Chuẩn tương thích ngược với Frontend: SPACEIN-WALLET:{wallet.id}:{cardNumber}
        if (trimmed.StartsWith("SPACEIN-WALLET:", StringComparison.OrdinalIgnoreCase))
        {
            var parts = trimmed.Split(':');
            if (parts.Length >= 2 && Guid.TryParse(parts[1], out var legacyWalletId))
            {
                return new DecodedWalletQrResult(true, null, legacyWalletId, null);
            }
        }

        // 3. Fallback nếu mã QR chứa raw GUID
        if (Guid.TryParse(trimmed, out var rawGuid))
        {
            return new DecodedWalletQrResult(true, rawGuid, null, null);
        }

        return new DecodedWalletQrResult(false, null, null, "Định dạng mã QR không được hỗ trợ.");
    }

    public string BuildQrImageUrl(string qrData, int size = 250)
    {
        return $"https://api.qrserver.com/v1/create-qr-code/?size={size}x{size}&data={Uri.EscapeDataString(qrData)}";
    }

    private string ComputeSignature(string data)
    {
        using var hmac = new HMACSHA256(_secretBytes);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}

