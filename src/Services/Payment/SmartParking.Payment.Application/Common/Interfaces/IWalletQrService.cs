namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Kết quả giải mã và kiểm tra mã Static QR ví.
/// </summary>
public record DecodedWalletQrResult(
    bool IsValid,
    Guid? UserId,
    Guid? WalletId,
    string? Error);

/// <summary>
/// Service quản lý sinh chuỗi mã QR tĩnh có chữ ký bảo mật và giải mã định danh ví cho SPACEIN.
/// </summary>
public interface IWalletQrService
{
    /// <summary>
    /// Sinh chuỗi payload Static QR có chữ ký HMAC-SHA256 bảo mật chống giả mạo.
    /// </summary>
    string GenerateStaticQrPayload(Guid userId, Guid walletId);

    /// <summary>
    /// Giải mã và kiểm tra chữ ký payload QR tĩnh (hỗ trợ cả chuẩn HMAC và chuẩn tương thích ngược với FE).
    /// </summary>
    DecodedWalletQrResult DecodeStaticQr(string qrData);

    /// <summary>
    /// Tạo URL hình ảnh mã QR chuẩn hiển thị trên giao diện người dùng.
    /// </summary>
    string BuildQrImageUrl(string qrData, int size = 250);
}

