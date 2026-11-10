using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Interfaces;

/// <summary>
/// Repository interface for Wallet and WalletTransaction persistence operations.
/// </summary>
public interface IWalletRepository
{
    /// <summary>
    /// Lấy thông tin ví theo mã người dùng.
    /// </summary>
    Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy thông tin ví theo mã định danh duy nhất của ví.
    /// </summary>
    Task<Wallet?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Thêm một thực thể ví mới vào cơ sở dữ liệu.
    /// </summary>
    Task AddAsync(Wallet wallet, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cập nhật thông tin ví trong cơ sở dữ liệu.
    /// </summary>
    Task UpdateAsync(Wallet wallet, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ghi nhận một giao dịch biến động số dư ví.
    /// </summary>
    Task AddTransactionAsync(WalletTransaction transaction, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy danh sách giao dịch ví có phân trang và lọc theo loại giao dịch.
    /// </summary>
    Task<IReadOnlyList<WalletTransaction>> GetTransactionsByWalletIdAsync(
        Guid walletId,
        int page,
        int pageSize,
        WalletTransactionType? type = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Đếm tổng số giao dịch ví để phục vụ phân trang.
    /// </summary>
    Task<int> CountTransactionsByWalletIdAsync(
        Guid walletId,
        WalletTransactionType? type = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy chi tiết một giao dịch ví theo mã giao dịch.
    /// </summary>
    Task<WalletTransaction?> GetTransactionByIdAsync(Guid transactionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tính tổng số tiền chi tiêu (thanh toán đặt chỗ, chuyển tiền) của ví từ mốc thời gian UTC (ví dụ từ đầu ngày).
    /// </summary>
    Task<decimal> GetDailySpentAmountAsync(Guid walletId, DateTime fromUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a refund with this reference (the refunded payment's id) was already credited to any wallet.
    /// </summary>
    /// <param name="referenceId">Reference of the refund.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when such a refund exists.</returns>
    Task<bool> HasRefundForReferenceAsync(string referenceId, CancellationToken cancellationToken = default);
}

