using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// A booking made in peak hours is prepaid with the peak surcharge included (for example 48 000 VND for 2 h). The booked
/// stay is billed at x1.0 by Session, so leaving inside the paid window owes nothing; an overstay keeps the existing rule
/// (full stay fee minus the prepaid amount, never negative).
/// </summary>
public class ConfirmCheckOutPeakPrepaidTests
{
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IPrepaidBookingLookup> _prepaid = new();
    private readonly Guid _lotId = Guid.NewGuid();

    /// <summary>
    /// Creates the handler under test with a clock frozen at 10:00 Vietnam time.
    /// </summary>
    /// <returns>The handler.</returns>
    private ConfirmCheckOutCommandHandler CreateHandler() =>
        new(
            _sessions.Object,
            new Mock<IUnitOfWork>().Object,
            new Mock<ISessionImageStorage>().Object,
            new Mock<IParkingLotGrpcGateway>().Object,
            new Mock<INotificationSender>().Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance,
            FixedTimeProvider.Daytime,
            _prepaid.Object);

    /// <summary>
    /// Opens a booked-stay session (linked to a reservation, standard x1.0 pricing) that has lasted the given time.
    /// </summary>
    /// <param name="minutesParked">Minutes since check-in.</param>
    /// <returns>The session.</returns>
    private ParkingSession ArrangeBookedSession(int minutesParked)
    {
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: _lotId,
            slotId: Guid.NewGuid(),
            slotCode: "A01",
            entryLicensePlate: "51H-611.01",
            entryFullImagePath: "sessions/test/entry-full.jpg",
            entryCroppedPlatePath: "sessions/test/entry-plate.jpg",
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-minutesParked),
            reservationId: Guid.NewGuid());
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        return session;
    }

    /// <summary>
    /// Returns the reservation linked to the session as the prepaid booking.
    /// </summary>
    /// <param name="session">The booked-stay session.</param>
    /// <param name="prepaidVnd">Amount paid when booking (peak surcharge included).</param>
    /// <param name="start">Start of the paid window.</param>
    /// <param name="end">End of the paid window.</param>
    private void ArrangeBooking(ParkingSession session, long prepaidVnd, DateTime? start, DateTime? end) =>
        _prepaid
            .Setup(p => p.FindAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(
                session.ReservationId!.Value, "RSV-PEAK", prepaidVnd, StartTimeUtc: start, EndTimeUtc: end));

    /// <summary>
    /// Builds a staff check-out command for the session.
    /// </summary>
    /// <param name="session">The session leaving.</param>
    /// <returns>The command.</returns>
    private ConfirmCheckOutCommand CheckOut(ParkingSession session) =>
        new(
            SessionId: session.Id,
            EntryLicensePlate: "51H-611.01",
            ExitLicensePlate: "51H-611.01",
            AssignedSlot: "A01",
            Confidence: 95,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: _lotId,
            CallerRole: "Staff",
            FeeOverrideReason: null);

    /// <summary>Exit inside the paid 2 h window with the scaled prepaid amount: nothing is owed.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ExitInsidePaidWindow_WithScaledPrepaid_OwesNothing()
    {
        var session = ArrangeBookedSession(120);
        ArrangeBooking(session, 48_000, session.EntryTimeUtc.AddMinutes(-5), FixedTimeProvider.DaytimeUtc.AddMinutes(30));

        var result = await CreateHandler().Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(0);
        session.Notes.Should().Contain("RSV-PEAK");
    }

    /// <summary>Leaving exactly when the paid window ends is still inside it.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ExitExactlyAtWindowEnd_OwesNothing()
    {
        var session = ArrangeBookedSession(120);
        ArrangeBooking(session, 48_000, session.EntryTimeUtc, FixedTimeProvider.DaytimeUtc);

        var result = await CreateHandler().Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(0);
    }

    /// <summary>Even without the window dates, the scaled prepaid amount (48 000) covers the 40 000 stay fee.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ExitWithoutWindowInfo_ScaledPrepaidCoversStayFee()
    {
        var session = ArrangeBookedSession(120);
        ArrangeBooking(session, 48_000, null, null);

        var result = await CreateHandler().Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(0);
    }

    /// <summary>
    /// Overstay rule is unchanged: the stay is billed at x1.0 (180 min = 50 000) and the prepaid amount is credited.
    /// </summary>
    /// <param name="prepaidVnd">Amount paid when booking.</param>
    /// <param name="expectedOwed">Amount to collect at the gate.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(40_000, 10_000)]
    [InlineData(48_000, 2_000)]
    [InlineData(60_000, 0)]
    public async Task Overstay_OwesStayFeeMinusPrepaid_FeeStaysAtStandardRate(long prepaidVnd, long expectedOwed)
    {
        var session = ArrangeBookedSession(180);
        ArrangeBooking(
            session, prepaidVnd, session.EntryTimeUtc, FixedTimeProvider.DaytimeUtc.AddMinutes(-60));

        var result = await CreateHandler().Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(expectedOwed);
    }

    /// <summary>The pure rule: inside the window 0; outside it the prepaid amount is a credit that never goes negative.</summary>
    /// <param name="computedFee">Stay fee at the gate.</param>
    /// <param name="prepaid">Amount paid when booking.</param>
    /// <param name="exitOffsetMinutes">Exit minus window end, in minutes.</param>
    /// <param name="expected">Amount to collect.</param>
    [Theory]
    [InlineData(40_000, 48_000, 0, 0)]
    [InlineData(40_000, 48_000, -1, 0)]
    [InlineData(50_000, 48_000, 1, 2_000)]
    [InlineData(50_000, 48_000, 60, 2_000)]
    [InlineData(40_000, 48_000, 1, 0)]
    public void Remaining_UsesWindowEndAsInclusiveBoundary(long computedFee, long prepaid, int exitOffsetMinutes, long expected)
    {
        var entry = new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc);
        var end = entry.AddHours(2);
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RSV", prepaid, StartTimeUtc: entry, EndTimeUtc: end);

        PrepaidBookingFee.Remaining(computedFee, booking, entry, end.AddMinutes(exitOffsetMinutes)).Should().Be(expected);
    }
}
