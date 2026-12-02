using System.Text;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;

/// <summary>
/// Resolves which reservations are currently checked into the parking lot without issuing N+1 gRPC calls.
/// </summary>
internal static class ReservationCheckInResolver
{
    /// <summary>
    /// Evaluates active parking status across a set of reservations using a single batched gRPC lookup when available.
    /// </summary>
    /// <param name="reservations">Candidate reservations to inspect.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="sessionActivity">Optional session activity client.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Set of reservation IDs that are currently checked into the parking lot.</returns>
    public static async Task<HashSet<Guid>> ResolveCheckedInIdsAsync(
        IReadOnlyCollection<Reservation> reservations,
        DateTime nowUtc,
        ISessionActivityClient? sessionActivity,
        CancellationToken cancellationToken)
    {
        var checkedInIds = new HashSet<Guid>();
        if (sessionActivity == null || reservations.Count == 0)
        {
            return checkedInIds;
        }

        var eligible = reservations
            .Where(r => r.Status == ReservationStatus.Confirmed && r.EndTime >= nowUtc)
            .ToList();

        if (eligible.Count == 0)
        {
            return checkedInIds;
        }

        try
        {
            var uniquePlates = eligible
                .Select(r => r.PlateNumber)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var batchMap = await sessionActivity.GetActiveSessionsByPlatesAsync(uniquePlates, cancellationToken);
            if (batchMap != null)
            {
                foreach (var reservation in eligible)
                {
                    var key = NormalizeAlphanumericPlate(reservation.PlateNumber);
                    if (string.IsNullOrEmpty(key) || !batchMap.TryGetValue(key, out var info) || !info.HasActiveSession)
                    {
                        continue;
                    }

                    if (info.ReservationId == reservation.Id ||
                        (reservation.BookingType == BookingType.Monthly && reservation.StartTime <= nowUtc))
                    {
                        checkedInIds.Add(reservation.Id);
                    }
                }
                return checkedInIds;
            }

            foreach (var reservation in eligible)
            {
                if (await sessionActivity.IsParkedUnderReservationAsync(reservation.PlateNumber, reservation.Id, cancellationToken) ||
                    (reservation.BookingType == BookingType.Monthly &&
                     reservation.StartTime <= nowUtc &&
                     await sessionActivity.HasActiveSessionAsync(reservation.PlateNumber, cancellationToken)))
                {
                    checkedInIds.Add(reservation.Id);
                }
            }
        }
        catch (ServiceUnavailableException)
        {
            return new HashSet<Guid>();
        }

        return checkedInIds;
    }

    /// <summary>
    /// Strips non-alphanumeric separators and converts a plate string to uppercase to match Session plate normalization.
    /// </summary>
    /// <param name="plate">Raw vehicle plate string.</param>
    /// <returns>Uppercase alphanumeric plate key.</returns>
    internal static string NormalizeAlphanumericPlate(string? plate)
    {
        if (string.IsNullOrWhiteSpace(plate))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(plate.Length);
        foreach (var ch in plate)
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                sb.Append(char.ToUpperInvariant(ch));
            }
        }
        return sb.ToString();
    }
}
