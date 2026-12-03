using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Domain.Entities;

/// <summary>
/// Represents an extension of an hourly confirmed reservation's end time.
/// </summary>
public class ReservationExtension
{
    /// <summary>
    /// Unique identifier of the extension record (also used as order reference when paying now).
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Identifier of the parent reservation.
    /// </summary>
    public Guid ReservationId { get; private set; }

    /// <summary>
    /// Identifier of the owner user who requested the extension.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Reservation end time before this extension (UTC).
    /// </summary>
    public DateTime OldEndTime { get; private set; }

    /// <summary>
    /// Reservation end time after this extension (UTC).
    /// </summary>
    public DateTime NewEndTime { get; private set; }

    /// <summary>
    /// Incremental fee for the extended period in whole VND.
    /// </summary>
    public long AmountVnd { get; private set; }

    /// <summary>
    /// Whether the driver chose to pay immediately (<c>true</c>) or at the exit gate (<c>false</c>).
    /// </summary>
    public bool PayNow { get; private set; }

    /// <summary>
    /// Current payment settlement status of this extension.
    /// </summary>
    public ReservationExtensionStatus Status { get; private set; }

    /// <summary>
    /// UTC timestamp when the extension was created.
    /// </summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    /// UTC timestamp when payment for this extension was confirmed, if paid.
    /// </summary>
    public DateTime? PaidAt { get; private set; }

    /// <summary>
    /// Verified PaymentTransaction identifier from Payment Service, if paid.
    /// </summary>
    public Guid? PaymentTransactionId { get; private set; }

    /// <summary>
    /// Parent reservation navigation property.
    /// </summary>
    public Reservation Reservation { get; private set; } = null!;

    private ReservationExtension() { }

    /// <summary>
    /// Creates a new <see cref="ReservationExtension"/> record for an immediate slot extension.
    /// </summary>
    /// <param name="reservationId">Parent reservation identifier.</param>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="oldEndTimeUtc">Previous end time in UTC.</param>
    /// <param name="newEndTimeUtc">Extended end time in UTC.</param>
    /// <param name="amountVnd">Additional fee in VND.</param>
    /// <param name="payNow">True to require immediate payment; false to pay at exit.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <returns>The created <see cref="ReservationExtension"/>.</returns>
    public static ReservationExtension Create(
        Guid reservationId,
        Guid userId,
        DateTime oldEndTimeUtc,
        DateTime newEndTimeUtc,
        long amountVnd,
        bool payNow,
        DateTime nowUtc)
    {
        if (reservationId == Guid.Empty)
        {
            throw new ArgumentException("Reservation ID must not be empty.", nameof(reservationId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User ID must not be empty.", nameof(userId));
        }

        var oldEnd = NormalizeUtc(oldEndTimeUtc);
        var newEnd = NormalizeUtc(newEndTimeUtc);
        if (newEnd <= oldEnd)
        {
            throw new ArgumentException("New end time must be later than old end time.", nameof(newEndTimeUtc));
        }

        if (amountVnd < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountVnd), amountVnd, "Extension amount must not be negative.");
        }

        return new ReservationExtension
        {
            Id = Guid.NewGuid(),
            ReservationId = reservationId,
            UserId = userId,
            OldEndTime = oldEnd,
            NewEndTime = newEnd,
            AmountVnd = amountVnd,
            PayNow = payNow,
            Status = payNow ? ReservationExtensionStatus.AwaitingPayment : ReservationExtensionStatus.PayAtExit,
            CreatedAt = NormalizeUtc(nowUtc)
        };
    }

    /// <summary>
    /// Marks an awaiting-payment extension as paid idempotently.
    /// </summary>
    /// <param name="paymentTransactionId">Verified payment transaction ID.</param>
    /// <param name="paidAtUtc">Payment completion timestamp in UTC.</param>
    public void MarkAsPaid(Guid? paymentTransactionId, DateTime paidAtUtc)
    {
        if (Status == ReservationExtensionStatus.Paid)
        {
            return;
        }

        if (Status != ReservationExtensionStatus.AwaitingPayment)
        {
            throw new InvalidOperationException($"Chỉ có thể xác nhận thanh toán cho gia hạn ở trạng thái AwaitingPayment (hiện tại: {Status}).");
        }

        Status = ReservationExtensionStatus.Paid;
        PaymentTransactionId = paymentTransactionId;
        PaidAt = NormalizeUtc(paidAtUtc);
    }

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
