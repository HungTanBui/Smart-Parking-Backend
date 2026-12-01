using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;

/// <summary>
/// Checks the code the driver shows at the exit, so a matching plate alone cannot take a car out:
/// a walk-in shows the ticket number printed at entry, while a monthly pass holder shows the pass code.
/// </summary>
public static class ExitTicketCheck
{
    /// <summary>Longest code the operator may type.</summary>
    public const int MaxCodeLength = 32;

    /// <summary>Longest lost-ticket reason.</summary>
    public const int MaxLostTicketReasonLength = 200;

    /// <summary>
    /// Verifies the exit code of a walk-in or monthly pass stay and restricts lost-ticket handling to walk-ins.
    /// </summary>
    /// <param name="session">The session being closed.</param>
    /// <param name="booking">The booking Booking matched to the session's plate, or null when there is none or Booking cannot be reached.</param>
    /// <param name="typedCode">The ticket number or pass code typed by the operator: the whole code or its last 6 characters.</param>
    /// <param name="lostTicketReason">Why the car may leave without its code (for example the ID card and registration were checked).</param>
    /// <returns>The trimmed lost-ticket reason when the operator used it, otherwise null.</returns>
    /// <exception cref="BadRequestException">The code is missing (400, EXIT_CODE_REQUIRED) or does not belong to this stay (400, EXIT_CODE_MISMATCH).</exception>
    /// <remarks>
    /// A booked stay is not checked here: the reservation code belongs to the booking flow.
    /// When Booking cannot be reached the vehicle is treated as a walk-in, so the operator may use the lost-ticket path.
    /// </remarks>
    public static string? Verify(ParkingSession session, PrepaidBookingInfo? booking, string? typedCode, string? lostTicketReason)
    {
        // TODO(booking owners): booked stays should also show their RES code at the exit; left to the booking flow.
        if (session.ReservationId != null || booking is { IsMonthly: false })
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(lostTicketReason))
        {
            if (booking is { IsMonthly: true })
            {
                throw new BadRequestException(SessionMessages.MonthlyPassLostTicketNotAllowed, ErrorCodes.ExitCodeRequired);
            }
            return lostTicketReason.Trim();
        }

        var monthly = booking is { IsMonthly: true };
        if (string.IsNullOrWhiteSpace(typedCode))
        {
            throw new BadRequestException(
                monthly ? SessionMessages.MonthlyPassCodeRequired : SessionMessages.ExitTicketRequired,
                ErrorCodes.ExitCodeRequired);
        }

        var expected = monthly ? booking!.ReservationCode : session.SessionCode;
        if (!Matches(typedCode, expected))
        {
            throw new BadRequestException(
                monthly ? SessionMessages.MonthlyPassCodeMismatch : SessionMessages.ExitTicketMismatch,
                ErrorCodes.ExitCodeMismatch);
        }

        return null;
    }

    /// <summary>
    /// Whether the typed code is the whole <paramref name="expected"/> code or its last 6 characters after the last dash.
    /// </summary>
    /// <param name="typedCode">What the operator typed; spaces and case are ignored.</param>
    /// <param name="expected">The real code, such as SES-20261122-A1B2C3 or SUB-20261120-123456.</param>
    /// <returns>True when the codes match.</returns>
    public static bool Matches(string? typedCode, string? expected)
    {
        var typed = SessionTicketNumber.Normalize(typedCode);
        var real = SessionTicketNumber.Normalize(expected);
        if (typed.Length == 0 || real.Length == 0)
        {
            return false;
        }

        return typed == real || (SessionTicketNumber.IsShort(typed) && real.EndsWith("-" + typed, StringComparison.Ordinal));
    }
}
