namespace SmartParking.Shared.Contracts.Auditing;

/// <summary>Module names (route segment of GET /api/v1/audit-logs/{module}).</summary>
public static class AuditModules
{
    public const string Identity = "identity";
    public const string Parking = "parking";
    public const string Session = "session";
    public const string Payment = "payment";
    public const string Booking = "booking";
    public const string Workforce = "workforce";
}

public static class AuditActions
{
    // Identity
    public const string UserCreate = "user.create";
    public const string UserRoleChange = "user.role.change";
    public const string UserStatusChange = "user.status.change";
    public const string UserDeactivate = "user.deactivate";

    // Parking
    public const string LotCreate = "lot.create";
    public const string LotUpdate = "lot.update";
    public const string LotStatusChange = "lot.status.change";
    public const string LotManagerAssign = "lot.manager.assign";
    public const string PricingUpdate = "pricing.update";
    public const string PolicyPublish = "policy.publish";
    public const string PolicyDelete = "policy.delete";
    public const string StructureDelete = "structure.delete";
    public const string StaffAssign = "staff.assign";
    public const string StaffTransfer = "staff.transfer";
    public const string StaffRevoke = "staff.revoke";
    public const string AccessDenied = "access.denied";

    // Session
    public const string SessionFeeOverride = "session.fee.override";

    // Payment
    public const string PaymentCashRecord = "payment.cash.record";
    public const string PaymentWalletAutoPay = "payment.wallet.auto_pay";
    public const string RefundCashPaidOut = "refund.cash.paid_out";

    // Booking
    public const string ReservationCancelOnBehalf = "reservation.cancel_on_behalf";

    // Workforce
    public const string AttendanceEdit = "attendance.edit";
    public const string PayrollAdjust = "payroll.adjust";
    public const string PayrollReopen = "payroll.reopen";
    public const string PayrollMarkPaid = "payroll.mark_paid";
    public const string PayrollApprove = "payroll.approve";
    public const string PayrollFinalize = "payroll.finalize";
}
