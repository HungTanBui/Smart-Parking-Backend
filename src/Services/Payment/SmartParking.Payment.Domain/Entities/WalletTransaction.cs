using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Thực thể ghi nhận lịch sử biến động số dư và các giao dịch nạp, rút, thanh toán trên ví.
/// </summary>
public class WalletTransaction
{
    /// <summary>
    /// Mã định danh duy nhất của giao dịch ví.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Khóa ngoại liên kết tới ví thanh toán.
    /// </summary>
    public Guid WalletId { get; private set; }

    /// <summary>
    /// Mã người dùng thực hiện giao dịch.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Loại giao dịch (Nạp tiền, Rút tiền, Thanh toán, Hoàn tiền).
    /// </summary>
    public WalletTransactionType TransactionType { get; private set; }

    /// <summary>
    /// Số tiền phát sinh giao dịch (VND). Luôn là giá trị dương.
    /// </summary>
    public decimal Amount { get; private set; }

    /// <summary>
    /// Số dư ví ngay trước khi thực hiện giao dịch.
    /// </summary>
    public decimal BalanceBefore { get; private set; }

    /// <summary>
    /// Số dư ví ngay sau khi thực hiện giao dịch.
    /// </summary>
    public decimal BalanceAfter { get; private set; }

    /// <summary>
    /// Trạng thái xử lý của giao dịch (Pending, Completed, Failed, Cancelled).
    /// </summary>
    public WalletTransactionStatus Status { get; private set; }

    /// <summary>
    /// Nội dung hoặc mô tả chi tiết giao dịch.
    /// </summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>
    /// Mã tham chiếu thực thể nghiệp vụ liên quan (ví dụ Booking ID, Payment ID, OrderCode).
    /// </summary>
    public string? ReferenceId { get; private set; }

    /// <summary>
    /// Tên ngân hàng nhận tiền (cho giao dịch rút tiền).
    /// </summary>
    public string? BankName { get; private set; }

    /// <summary>
    /// Số tài khoản ngân hàng (cho giao dịch rút tiền).
    /// </summary>
    public string? BankAccountNumber { get; private set; }

    /// <summary>
    /// Tên chủ tài khoản thụ hưởng (cho giao dịch rút tiền).
    /// </summary>
    public string? BankAccountHolder { get; private set; }

    /// <summary>
    /// Thời điểm khởi tạo giao dịch (UTC).
    /// </summary>
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    /// <summary>
    /// Thời điểm giao dịch hoàn tất thành công (UTC).
    /// </summary>
    public DateTime? CompletedAt { get; private set; }

    /// <summary>
    /// Navigation property tới thực thể Wallet.
    /// </summary>
    public Wallet Wallet { get; private set; } = null!;

    /// <summary>
    /// Protected constructor phục vụ EF Core.
    /// </summary>
    protected WalletTransaction() { }

    /// <summary>
    /// Tạo bản ghi giao dịch nạp tiền vào ví.
    /// </summary>
    public static WalletTransaction CreateTopup(
        Guid walletId,
        Guid userId,
        decimal amount,
        decimal balanceBefore,
        string description,
        string? referenceId = null)
    {
        var now = DateTime.UtcNow;
        return new WalletTransaction
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            UserId = userId,
            TransactionType = WalletTransactionType.Topup,
            Amount = amount,
            BalanceBefore = balanceBefore,
            BalanceAfter = balanceBefore + amount,
            Status = WalletTransactionStatus.Completed,
            Description = string.IsNullOrWhiteSpace(description) ? "Nạp tiền vào ví" : description.Trim(),
            ReferenceId = referenceId?.Trim(),
            CreatedAt = now,
            CompletedAt = now
        };
    }

    /// <summary>
    /// Tạo bản ghi giao dịch rút tiền từ ví về tài khoản ngân hàng.
    /// </summary>
    public static WalletTransaction CreateWithdraw(
        Guid walletId,
        Guid userId,
        decimal amount,
        decimal balanceBefore,
        string bankName,
        string bankAccountNumber,
        string bankAccountHolder,
        string description,
        string? referenceId = null)
    {
        var now = DateTime.UtcNow;
        return new WalletTransaction
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            UserId = userId,
            TransactionType = WalletTransactionType.Withdraw,
            Amount = amount,
            BalanceBefore = balanceBefore,
            BalanceAfter = balanceBefore - amount,
            Status = WalletTransactionStatus.Completed,
            BankName = bankName.Trim(),
            BankAccountNumber = bankAccountNumber.Trim(),
            BankAccountHolder = bankAccountHolder.Trim().ToUpperInvariant(),
            Description = string.IsNullOrWhiteSpace(description) ? $"Rút tiền về tài khoản ngân hàng {bankName}" : description.Trim(),
            ReferenceId = referenceId?.Trim(),
            CreatedAt = now,
            CompletedAt = now
        };
    }

    /// <summary>
    /// Tạo bản ghi giao dịch thanh toán đặt chỗ / phí đỗ xe trực tiếp từ ví.
    /// </summary>
    public static WalletTransaction CreatePayment(
        Guid walletId,
        Guid userId,
        decimal amount,
        decimal balanceBefore,
        string description,
        string? referenceId = null)
    {
        var now = DateTime.UtcNow;
        return new WalletTransaction
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            UserId = userId,
            TransactionType = WalletTransactionType.Payment,
            Amount = amount,
            BalanceBefore = balanceBefore,
            BalanceAfter = balanceBefore - amount,
            Status = WalletTransactionStatus.Completed,
            Description = string.IsNullOrWhiteSpace(description) ? "Thanh toán dịch vụ gửi xe" : description.Trim(),
            ReferenceId = referenceId?.Trim(),
            CreatedAt = now,
            CompletedAt = now
        };
    }

    /// <summary>
    /// Tạo bản ghi giao dịch hoàn tiền vào ví.
    /// </summary>
    public static WalletTransaction CreateRefund(
        Guid walletId,
        Guid userId,
        decimal amount,
        decimal balanceBefore,
        string description,
        string? referenceId = null)
    {
        var now = DateTime.UtcNow;
        return new WalletTransaction
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            UserId = userId,
            TransactionType = WalletTransactionType.Refund,
            Amount = amount,
            BalanceBefore = balanceBefore,
            BalanceAfter = balanceBefore + amount,
            Status = WalletTransactionStatus.Completed,
            Description = string.IsNullOrWhiteSpace(description) ? "Hoàn tiền dịch vụ" : description.Trim(),
            ReferenceId = referenceId?.Trim(),
            CreatedAt = now,
            CompletedAt = now
        };
    }

    /// <summary>
    /// Tạo bản ghi giao dịch chuyển tiền cho người dùng khác (tiền chuyển đi).
    /// </summary>
    public static WalletTransaction CreateTransferOut(
        Guid walletId,
        Guid userId,
        decimal amount,
        decimal balanceBefore,
        Guid receiverUserId,
        string description,
        string? referenceId = null)
    {
        var now = DateTime.UtcNow;
        return new WalletTransaction
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            UserId = userId,
            TransactionType = WalletTransactionType.TransferOut,
            Amount = amount,
            BalanceBefore = balanceBefore,
            BalanceAfter = balanceBefore - amount,
            Status = WalletTransactionStatus.Completed,
            Description = string.IsNullOrWhiteSpace(description) ? $"Chuyển tiền đến người dùng {receiverUserId}" : description.Trim(),
            ReferenceId = referenceId ?? receiverUserId.ToString(),
            CreatedAt = now,
            CompletedAt = now
        };
    }

    /// <summary>
    /// Tạo bản ghi giao dịch nhận tiền từ người dùng khác (tiền chuyển đến).
    /// </summary>
    public static WalletTransaction CreateTransferIn(
        Guid walletId,
        Guid userId,
        decimal amount,
        decimal balanceBefore,
        Guid senderUserId,
        string description,
        string? referenceId = null)
    {
        var now = DateTime.UtcNow;
        return new WalletTransaction
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            UserId = userId,
            TransactionType = WalletTransactionType.TransferIn,
            Amount = amount,
            BalanceBefore = balanceBefore,
            BalanceAfter = balanceBefore + amount,
            Status = WalletTransactionStatus.Completed,
            Description = string.IsNullOrWhiteSpace(description) ? $"Nhận tiền từ người dùng {senderUserId}" : description.Trim(),
            ReferenceId = referenceId ?? senderUserId.ToString(),
            CreatedAt = now,
            CompletedAt = now
        };
    }

    /// <summary>
    /// Creates a completed wallet balance adjustment record for an increase or decrease.
    /// </summary>
    /// <param name="walletId">The identifier of the wallet being adjusted.</param>
    /// <param name="userId">The identifier of the wallet owner.</param>
    /// <param name="balanceBefore">The wallet balance before the adjustment.</param>
    /// <param name="balanceAfter">The wallet balance after the adjustment.</param>
    /// <param name="description">The adjustment reason stored in the transaction history.</param>
    /// <param name="referenceId">An optional reference identifier for the adjustment request.</param>
    /// <returns>A completed wallet adjustment transaction.</returns>
    public static WalletTransaction CreateAdjustment(
        Guid walletId,
        Guid userId,
        decimal balanceBefore,
        decimal balanceAfter,
        string description,
        string? referenceId = null)
    {
        if (walletId == Guid.Empty)
        {
            throw new ArgumentException("Mã ví không được để trống.", nameof(walletId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Mã người dùng không được để trống.", nameof(userId));
        }

        if (balanceBefore < 0 || balanceAfter < 0)
        {
            throw new ArgumentException("Số dư điều chỉnh không được âm.");
        }

        var amount = Math.Abs(balanceAfter - balanceBefore);
        if (amount == 0)
        {
            throw new ArgumentException("Số dư trước và sau điều chỉnh phải khác nhau.");
        }

        var now = DateTime.UtcNow;
        return new WalletTransaction
        {
            Id = Guid.NewGuid(),
            WalletId = walletId,
            UserId = userId,
            TransactionType = WalletTransactionType.Adjustment,
            Amount = amount,
            BalanceBefore = balanceBefore,
            BalanceAfter = balanceAfter,
            Status = WalletTransactionStatus.Completed,
            Description = string.IsNullOrWhiteSpace(description) ? "Điều chỉnh số dư ví" : description.Trim(),
            ReferenceId = referenceId?.Trim(),
            CreatedAt = now,
            CompletedAt = now
        };
    }
}
