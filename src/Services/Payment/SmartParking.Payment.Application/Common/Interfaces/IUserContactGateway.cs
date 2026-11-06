namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Thông tin liên lạc của người dùng được truy xuất từ dịch vụ Identity.
/// </summary>
public record UserContactInfo(
    Guid UserId,
    string Email,
    string PhoneNumber,
    string FullName);

/// <summary>
/// Gateway giao tiếp với Identity Service để lấy thông tin liên lạc (Email, Số điện thoại) của người dùng.
/// </summary>
public interface IUserContactGateway
{
    /// <summary>
    /// Lấy thông tin liên lạc của người dùng theo UserId.
    /// </summary>
    Task<UserContactInfo?> GetUserContactAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy thông tin liên lạc của người dùng theo Số điện thoại phục vụ tính năng chuyển tiền ví.
    /// </summary>
    Task<UserContactInfo?> GetUserByPhoneAsync(string phoneNumber, CancellationToken cancellationToken = default);
}
