using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// US-5.5: a matching plate alone cannot take a car out. A walk-in shows its ticket number and a monthly pass holder
/// its pass code, unless the operator records why the driver lost it. Booked stays are left to the booking flow.
/// </summary>
public class ExitTicketCheckTests
{
    private const string Plate = "51K-882.99";
    private const string PassCode = "SUB-20261120-123456";

    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ISessionImageStorage> _images = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLot = new();
    private readonly Mock<INotificationSender> _notifications = new();
    private readonly Mock<IPrepaidBookingLookup> _bookings = new();
    private readonly Guid _lotId = Guid.NewGuid();

    private ConfirmCheckOutCommandHandler Handler() =>
        new(_sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object, _notifications.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance, FixedTimeProvider.Daytime, _bookings.Object);

    private ParkingSession Session(Guid? reservationId = null)
    {
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(), parkingLotId: _lotId, slotId: Guid.NewGuid(), slotCode: "B-07",
            entryLicensePlate: Plate, entryFullImagePath: "p/f.jpg", entryCroppedPlatePath: null,
            entryConfidence: 95, entryAutoAccepted: true, pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-60), reservationId: reservationId);
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        return session;
    }

    private void FoundByPlate(ParkingSession session, PrepaidBookingInfo booking) =>
        _bookings.Setup(b => b.FindForStayAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(booking);

    private static PrepaidBookingInfo MonthlyPass() =>
        new(Guid.NewGuid(), PassCode, 0, BookingType: "Monthly", EndTimeUtc: FixedTimeProvider.DaytimeUtc.AddDays(10));

    private ConfirmCheckOutCommand CheckOut(ParkingSession session, string? code = null, string? lostReason = null) =>
        new(SessionId: session.Id, EntryLicensePlate: Plate, ExitLicensePlate: Plate, AssignedSlot: null, Confidence: 95,
            TotalFeeVnd: null, FullImageBytes: null, FullImageContentType: null, CroppedPlateDataUrl: null,
            ParkingLotId: _lotId, StaffUserId: Guid.NewGuid(), StaffName: "Op", CallerRole: SessionRoles.Staff,
            ExitTicketCode: code, LostTicketReason: lostReason);

    private void NothingWasSaved()
    {
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        _parkingLot.Verify(g => g.ReleaseSlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WalkIn_LeavesWithTheWholeTicketNumber_OrItsLastSixCharacters()
    {
        var whole = Session();
        var shortForm = Session();

        (await Handler().Handle(CheckOut(whole, $" {whole.SessionCode.ToLowerInvariant()} "), default)).Status.Should().Be(nameof(ParkingSessionStatus.Completed));
        (await Handler().Handle(CheckOut(shortForm, shortForm.SessionCode[^6..].ToLowerInvariant()), default)).Status.Should().Be(nameof(ParkingSessionStatus.Completed));
        whole.Notes.Should().BeNull();
    }

    [Fact]
    public async Task WalkIn_WithoutTheTicket_IsRefused_AndNothingChanges()
    {
        var session = Session();

        var act = () => Handler().Handle(CheckOut(session, "   "), default);

        var error = (await act.Should().ThrowAsync<BadRequestException>()).Which;
        error.ErrorCode.Should().Be(ErrorCodes.ExitCodeRequired);
        error.Message.Should().Be(SessionMessages.ExitTicketRequired);
        session.Status.Should().Be(ParkingSessionStatus.Active);
        NothingWasSaved();
    }

    [Fact]
    public async Task WalkIn_WithAnotherCarsTicket_IsRefused()
    {
        var mine = Session();
        var other = Session();

        var act = () => Handler().Handle(CheckOut(mine, other.SessionCode), default);

        (await act.Should().ThrowAsync<BadRequestException>()).Which.ErrorCode.Should().Be(ErrorCodes.ExitCodeMismatch);
        mine.Status.Should().Be(ParkingSessionStatus.Active);
        NothingWasSaved();
    }

    [Fact]
    public async Task MonthlyPass_NeedsThePassCode_NotTheSessionTicket()
    {
        var session = Session();
        FoundByPlate(session, MonthlyPass());

        var missing = () => Handler().Handle(CheckOut(session), default);
        var wrong = () => Handler().Handle(CheckOut(session, session.SessionCode), default);

        (await missing.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(SessionMessages.MonthlyPassCodeRequired);
        (await wrong.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(SessionMessages.MonthlyPassCodeMismatch);
        NothingWasSaved();

        var result = await Handler().Handle(CheckOut(session, "123456"), default);
        result.TotalFeeVnd.Should().Be(0);
        session.Status.Should().Be(ParkingSessionStatus.Completed);
    }

    [Fact]
    public async Task LostTicket_LetsTheCarOut_AndKeepsTheReasonOnTheSession()
    {
        var walkIn = Session();
        var holder = Session();

        await Handler().Handle(CheckOut(walkIn, lostReason: "  Đã xem CCCD và cà vẹt  "), default);
        FoundByPlate(holder, MonthlyPass()); // same plate and entry time as the walk-in, so set up only after it left
        await Handler().Handle(CheckOut(holder, "000000", lostReason: "Mất điện thoại, đã xem CCCD"), default);

        walkIn.Status.Should().Be(ParkingSessionStatus.Completed);
        walkIn.Notes.Should().Be("Khách mất vé: Đã xem CCCD và cà vẹt");
        holder.Notes.Should().StartWith("Vé tháng " + PassCode).And.EndWith("Khách mất vé: Mất điện thoại, đã xem CCCD");
    }

    [Fact]
    public async Task BookedStays_AreNotAskedForACode()
    {
        var linked = Session(Guid.NewGuid());
        var byPlate = Session();
        FoundByPlate(byPlate, new PrepaidBookingInfo(Guid.NewGuid(), "RES-1", 30_000));

        await Handler().Handle(CheckOut(linked), default);
        await Handler().Handle(CheckOut(byPlate), default);

        linked.Status.Should().Be(ParkingSessionStatus.Completed);
        byPlate.Status.Should().Be(ParkingSessionStatus.Completed);
    }

    [Theory]
    [InlineData("SES-20261122-A1B2C3", "SES-20261122-A1B2C3", true)]
    [InlineData("a1b2c3", "SES-20261122-A1B2C3", true)]
    [InlineData("a1 b2 c3", "SES-20261122-A1B2C3", true)]
    [InlineData("123456", PassCode, true)]
    [InlineData("B2C3", "SES-20261122-A1B2C3", false)]
    [InlineData("20261122", "SES-20261122-A1B2C3", false)]
    [InlineData("ZZZZZZ", "SES-20261122-A1B2C3", false)]
    [InlineData("", "SES-20261122-A1B2C3", false)]
    [InlineData("A1B2C3", null, false)]
    public void Matches_TheWholeCodeOrTheLastSixCharacters(string typed, string? expected, bool matches) =>
        ExitTicketCheck.Matches(typed, expected).Should().Be(matches);

    [Fact]
    public void Validator_LimitsTheCodeAndTheLostTicketReason()
    {
        var validator = new ConfirmCheckOutCommandValidator();
        var session = Session();

        validator.Validate(CheckOut(session, new string('A', 33))).Errors.Should().ContainSingle(e => e.ErrorMessage == SessionMessages.ExitCodeTooLong);
        validator.Validate(CheckOut(session, lostReason: new string('x', 201))).Errors.Should().ContainSingle(e => e.ErrorMessage == SessionMessages.LostTicketReasonTooLong);
        validator.Validate(CheckOut(session, "A1B2C3", new string('x', 200))).IsValid.Should().BeTrue();
    }
}
