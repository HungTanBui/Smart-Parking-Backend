using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Services;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Thực thể Ví thanh toán đại diện cho tài khoản số dư trả trước của người dùng trong hệ thống.
/// </summary>
public class Wallet
{
    /// <summary>
    /// Mã định danh duy nhất của ví.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Mã định danh người dùng sở hữu ví.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Số dư khả dụng hiện tại trong ví (VND). Luôn lớn hơn hoặc bằng 0.
    /// </summary>
    public decimal Balance { get; private set; }

    /// <summary>
    /// Đơn vị tiền tệ lưu trữ (mặc định "VND").
    /// </summary>
    public string Currency { get; private set; } = "VND";

    /// <summary>
    /// Trạng thái hoạt động của ví (Active hoặc Locked).
    /// </summary>
    public WalletStatus Status { get; private set; } = WalletStatus.Active;

    /// <summary>
    /// Mã hash bảo mật của mã PIN ví (dùng cho rút tiền và chuyển tiền).
    /// </summary>
    public string? PinHash { get; private set; }

    /// <summary>
    /// Số lần nhập sai mã PIN liên tiếp gần nhất.
    /// </summary>
    public int FailedPinAttempts { get; private set; } = 0;

    /// <summary>
    /// Ngưỡng cảnh báo số dư thấp (VND). Mặc định 50,000 VND.
    /// Hệ thống sẽ hiển thị cảnh báo khi số dư khả dụng thấp hơn ngưỡng này.
    /// </summary>
    public decimal LowBalanceAlertThreshold { get; private set; } = 50000m;

    /// <summary>
    /// Hạn mức thanh toán không cần dùng mã PIN (VND / giao dịch). Mặc định 1,000,000 VND.
    /// Giao dịch có giá trị lớn hơn hạn mức này sẽ bắt buộc nhập mã PIN để xác thực.
    /// </summary>
    public decimal PinFreePaymentLimit { get; private set; } = 1000000m;

    /// <summary>
    /// Hạn mức chi tiêu tối đa trong 1 ngày (VND / ngày). Mặc định 5,000,000 VND.
    /// </summary>
    public decimal DailySpendingLimit { get; private set; } = 5000000m;

    /// <summary>
    /// Số điểm thưởng Loyalty khả dụng hiện tại (dùng để quy đổi).
    /// </summary>
    public int LoyaltyPoints { get; private set; } = 0;

    /// <summary>
    /// Tổng điểm thưởng tích lũy trọn đời (dùng để xét hạng thẻ, không bị giảm khi đổi điểm).
    /// </summary>
    public int LifetimeLoyaltyPoints { get; private set; } = 0;

    /// <summary>
    /// Hạng thành viên Loyalty hiện tại dựa trên <see cref="LifetimeLoyaltyPoints"/>.
    /// </summary>
    public LoyaltyTier LoyaltyTier => LoyaltyPolicyCalculator.CalculateTier(LifetimeLoyaltyPoints);

    /// <summary>
    /// Kiểm tra người dùng đã thiết lập mã PIN ví hay chưa.
    /// </summary>
    public bool HasPin => !string.IsNullOrWhiteSpace(PinHash);

    /// <summary>
    /// Kiểm tra số dư ví hiện tại có đang ở ngưỡng thấp cần cảnh báo hay không.
    /// </summary>
    public bool IsLowBalance => Balance < LowBalanceAlertThreshold;

    /// <summary>
    /// Token kiểm soát xung đột dữ liệu đồng thời (Optimistic Concurrency Control).
    /// </summary>
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    /// <summary>
    /// Thời điểm khởi tạo ví (UTC).
    /// </summary>
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    /// <summary>
    /// Thời điểm cập nhật số dư hoặc thông tin ví gần nhất (UTC).
    /// </summary>
    public DateTime? UpdatedAt { get; private set; }

    /// <summary>
    /// Danh sách các giao dịch phát sinh trên ví.
    /// </summary>
    public ICollection<WalletTransaction> Transactions { get; private set; } = new List<WalletTransaction>();

    /// <summary>
    /// Protected constructor phục vụ EF Core.
    /// </summary>
    protected Wallet() { }

    /// <summary>
    /// Khởi tạo một ví thanh toán mới cho người dùng.
    /// </summary>
    /// <param name="userId">Mã định danh người dùng.</param>
    /// <param name="initialBalance">Số dư khởi tạo ban đầu (mặc định 0).</param>
    /// <param name="currency">Đơn vị tiền tệ (mặc định "VND").</param>
    /// <returns>Thực thể <see cref="Wallet"/> mới tạo.</returns>
    public static Wallet Create(Guid userId, decimal initialBalance = 0m, string currency = "VND", string? pinHash = null)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Mã người dùng không được để trống.", nameof(userId));
        }

        if (initialBalance < 0)
        {
            throw new ArgumentException("Số dư khởi tạo không được âm.", nameof(initialBalance));
        }

        var now = DateTime.UtcNow;
        return new Wallet
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Balance = initialBalance,
            Currency = string.IsNullOrWhiteSpace(currency) ? "VND" : currency.Trim().ToUpperInvariant(),
            PinHash = pinHash,
            Status = WalletStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Nạp tiền vào ví.
    /// </summary>
    /// <param name="amount">Số tiền nạp (VND), phải lớn hơn 0.</param>
    public void Deposit(decimal amount)
    {
        if (Status != WalletStatus.Active)
        {
            throw new InvalidOperationException("Ví đang bị khóa, không thể thực hiện giao dịch nạp tiền.");
        }

        if (amount <= 0)
        {
            throw new ArgumentException("Số tiền nạp vào ví phải lớn hơn 0.", nameof(amount));
        }

        Balance += amount;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Rút tiền từ ví về tài khoản ngân hàng.
    /// </summary>
    /// <param name="amount">Số tiền muốn rút (VND), phải lớn hơn 0 và không vượt quá số dư.</param>
    public void Withdraw(decimal amount)
    {
        if (Status != WalletStatus.Active)
        {
            throw new InvalidOperationException("Ví đang bị khóa, không thể thực hiện giao dịch rút tiền.");
        }

        if (amount <= 0)
        {
            throw new ArgumentException("Số tiền rút phải lớn hơn 0.", nameof(amount));
        }

        if (Balance < amount)
        {
            throw new InvalidOperationException($"Số dư trong ví không đủ ({Balance:N0} VND) để thực hiện rút {amount:N0} VND.");
        }

        Balance -= amount;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Trừ tiền trực tiếp từ ví để thanh toán dịch vụ (ví dụ: đặt trước chỗ đỗ xe hoặc phí gửi xe).
    /// </summary>
    /// <param name="amount">Số tiền thanh toán (VND), phải lớn hơn 0 và không vượt quá số dư.</param>
    public void Deduct(decimal amount)
    {
        if (Status != WalletStatus.Active)
        {
            throw new InvalidOperationException("Ví đang bị khóa, không thể thực hiện giao dịch thanh toán.");
        }

        if (amount <= 0)
        {
            throw new ArgumentException("Số tiền thanh toán phải lớn hơn 0.", nameof(amount));
        }

        if (Balance < amount)
        {
            throw new InvalidOperationException($"Số dư ví không đủ ({Balance:N0} VND) để thanh toán số tiền {amount:N0} VND.");
        }

        Balance -= amount;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Hoàn trả tiền vào ví do đơn hàng hoặc đặt chỗ bị hủy.
    /// </summary>
    /// <param name="amount">Số tiền hoàn trả (VND), phải lớn hơn 0.</param>
    public void Refund(decimal amount)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("Số tiền hoàn trả phải lớn hơn 0.", nameof(amount));
        }

        Balance += amount;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Khóa ví (ngăn chặn mọi giao dịch nạp, rút, thanh toán).
    /// </summary>
    public void Lock()
    {
        Status = WalletStatus.Locked;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Mở khóa ví để hoạt động trở lại.
    /// </summary>
    public void Unlock()
    {
        Status = WalletStatus.Active;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Thiết lập mã PIN lần đầu cho ví.
    /// </summary>
    /// <param name="pinHash">Chuỗi hash của mã PIN.</param>
    public void SetPin(string pinHash)
    {
        if (Status != WalletStatus.Active)
        {
            throw new InvalidOperationException("Ví đang bị khóa, không thể thiết lập mã PIN.");
        }

        if (HasPin)
        {
            throw new InvalidOperationException("Ví đã có mã PIN. Vui lòng sử dụng chức năng đổi mã PIN.");
        }

        if (string.IsNullOrWhiteSpace(pinHash))
        {
            throw new ArgumentException("Mã PIN hash không được để trống.", nameof(pinHash));
        }

        PinHash = pinHash;
        FailedPinAttempts = 0;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Cập nhật mã PIN mới cho ví sau khi đã xác thực mã PIN cũ.
    /// </summary>
    /// <param name="newPinHash">Chuỗi hash của mã PIN mới.</param>
    public void ChangePin(string newPinHash)
    {
        if (Status != WalletStatus.Active)
        {
            throw new InvalidOperationException("Ví đang bị khóa, không thể đổi mã PIN.");
        }

        if (!HasPin)
        {
            throw new InvalidOperationException("Ví chưa có mã PIN. Vui lòng thiết lập mã PIN trước.");
        }

        if (string.IsNullOrWhiteSpace(newPinHash))
        {
            throw new ArgumentException("Mã PIN hash mới không được để trống.", nameof(newPinHash));
        }

        PinHash = newPinHash;
        FailedPinAttempts = 0;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Ghi nhận 1 lần nhập sai mã PIN. Nếu vượt quá số lần cho phép (5 lần), tự động tạm khóa ví.
    /// </summary>
    public void RecordFailedPinAttempt(int maxAttempts = 5)
    {
        FailedPinAttempts++;
        UpdatedAt = DateTime.UtcNow;

        if (FailedPinAttempts >= maxAttempts)
        {
            Lock();
        }
    }

    /// <summary>
    /// Đặt lại bộ đếm số lần nhập sai mã PIN về 0 khi nhập đúng.
    /// </summary>
    public void ResetFailedPinAttempts()
    {
        if (FailedPinAttempts > 0)
        {
            FailedPinAttempts = 0;
            UpdatedAt = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Cập nhật các hạn mức chi tiêu và ngưỡng cảnh báo số dư thấp của ví.
    /// </summary>
    /// <param name="lowBalanceAlertThreshold">Ngưỡng cảnh báo số dư thấp (VND).</param>
    /// <param name="pinFreePaymentLimit">Hạn mức thanh toán không cần mã PIN (VND / giao dịch).</param>
    /// <param name="dailySpendingLimit">Hạn mức chi tiêu tối đa trong 1 ngày (VND / ngày).</param>
    public void UpdateSettings(decimal lowBalanceAlertThreshold, decimal pinFreePaymentLimit, decimal dailySpendingLimit)
    {
        if (lowBalanceAlertThreshold < 0)
        {
            throw new ArgumentException("Ngưỡng cảnh báo số dư thấp không được âm.", nameof(lowBalanceAlertThreshold));
        }

        if (pinFreePaymentLimit < 0)
        {
            throw new ArgumentException("Hạn mức thanh toán không cần PIN không được âm.", nameof(pinFreePaymentLimit));
        }

        if (dailySpendingLimit < 0)
        {
            throw new ArgumentException("Hạn mức chi tiêu tối đa trong 1 ngày không được âm.", nameof(dailySpendingLimit));
        }

        LowBalanceAlertThreshold = lowBalanceAlertThreshold;
        PinFreePaymentLimit = pinFreePaymentLimit;
        DailySpendingLimit = dailySpendingLimit;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Cộng điểm thưởng Loyalty vào cả điểm khả dụng và tổng điểm tích lũy xét hạng.
    /// </summary>
    /// <param name="points">Số điểm được cộng (phải lớn hơn 0).</param>
    public void EarnLoyaltyPoints(int points)
    {
        if (points <= 0)
        {
            throw new ArgumentException("Số điểm thưởng phải lớn hơn 0.", nameof(points));
        }

        LoyaltyPoints += points;
        LifetimeLoyaltyPoints += points;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Trừ điểm thưởng khả dụng khi người dùng quy đổi sang tiền ví (không làm giảm <see cref="LifetimeLoyaltyPoints"/>).
    /// </summary>
    /// <param name="points">Số điểm quy đổi (tối thiểu 100 và chia hết cho 100).</param>
    public void RedeemLoyaltyPoints(int points)
    {
        if (Status != WalletStatus.Active)
        {
            throw new InvalidOperationException("Ví đang bị khóa, không thể quy đổi điểm.");
        }

        if (points < LoyaltyPolicyCalculator.MinimumRedeemPoints || points % LoyaltyPolicyCalculator.MinimumRedeemPoints != 0)
        {
            throw new ArgumentException(
                $"Số điểm quy đổi phải tối thiểu {LoyaltyPolicyCalculator.MinimumRedeemPoints} và là bội số của {LoyaltyPolicyCalculator.MinimumRedeemPoints}.",
                nameof(points));
        }

        if (LoyaltyPoints < points)
        {
            throw new InvalidOperationException($"Số điểm thưởng khả dụng không đủ ({LoyaltyPoints} điểm).");
        }

        LoyaltyPoints -= points;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Deducts available loyalty points when redeeming a parking discount voucher
    /// without reducing <see cref="LifetimeLoyaltyPoints"/> or altering wallet cash balance.
    /// </summary>
    /// <param name="pointsCost">Point cost of the selected voucher package.</param>
    public void RedeemPointsForVoucher(int pointsCost)
    {
        if (Status != WalletStatus.Active)
        {
            throw new InvalidOperationException("Ví đang bị khóa, không thể đổi voucher.");
        }

        if (pointsCost <= 0)
        {
            throw new ArgumentException("Số điểm đổi voucher phải lớn hơn 0.", nameof(pointsCost));
        }

        if (LoyaltyPoints < pointsCost)
        {
            throw new InvalidOperationException($"Số điểm thưởng khả dụng không đủ ({LoyaltyPoints} điểm).");
        }

        LoyaltyPoints -= pointsCost;
        UpdatedAt = DateTime.UtcNow;
    }
}

