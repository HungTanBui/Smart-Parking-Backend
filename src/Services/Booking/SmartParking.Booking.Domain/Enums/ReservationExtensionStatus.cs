namespace SmartParking.Booking.Domain.Enums;

/// <summary>
/// Payment settlement status for a reservation extension request.
/// </summary>
public enum ReservationExtensionStatus : byte
{
    /// <summary>
    /// Driver chose to pay now via wallet/gateway and payment confirmation is pending.
    /// </summary>
    AwaitingPayment = 1,

    /// <summary>
    /// Extension payment has been completed and verified.
    /// </summary>
    Paid = 2,

    /// <summary>
    /// Driver chose to pay the extension fee at the exit gate.
    /// </summary>
    PayAtExit = 3
}
