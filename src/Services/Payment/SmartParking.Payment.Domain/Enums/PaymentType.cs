namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Categorizes the business purpose of the parking payment.
/// </summary>
public enum PaymentType
{
    /// <summary>
    /// Hourly or block fee payment for a parking session upon check-out.
    /// </summary>
    SessionFee = 1,

    /// <summary>
    /// Periodic monthly parking card/slot subscription payment.
    /// </summary>
    MonthlySubscription = 2,

    /// <summary>
    /// Pre-booking fee for reserving a parking spot in advance.
    /// </summary>
    BookingDeposit = 3,

    /// <summary>
    /// Wallet balance top-up payment.
    /// </summary>
    WalletTopup = 4,

    /// <summary>
    /// Settlement of an overdue parking session fee or debt.
    /// </summary>
    DebtSettlement = 5,

    /// <summary>
    /// Ledger entry for a cash deposit that must be handed back at the lot counter (never credited to a wallet).
    /// Pending until staff mark it paid out, then Completed.
    /// </summary>
    CashRefund = 6,

    /// <summary>
    /// Payment for extending an hourly parking reservation's end time.
    /// </summary>
    BookingExtension = 7,

    /// <summary>
    /// General or miscellaneous fee payment.
    /// </summary>
    Other = 99
}
