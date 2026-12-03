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
/// US-5.5: walk-ins show their ticket or provide a documented lost-ticket reason; monthly pass holders show their pass code.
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
    private readonly Mock<ILostTicketDocumentRepository> _documents = new();
    private readonly Guid _documentId = Guid.NewGuid();
    private readonly Guid _lotId = Guid.NewGuid();

    /// <summary>Builds a checkout handler with the test dependencies.</summary>
    /// <returns>A checkout command handler.</returns>
    private ConfirmCheckOutCommandHandler Handler() =>
        new(_sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object, _notifications.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance, FixedTimeProvider.Daytime, _bookings.Object,
            lostTicketDocuments: _documents.Object);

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

    /// <summary>Builds a check-out command for the selected ticket state.</summary>
    /// <param name="session">Session to close.</param><param name="code">Typed ticket code.</param><param name="lostReason">Lost-ticket reason.</param>
    /// <returns>A check-out command with document ids when a lost-ticket reason is provided.</returns>
    private ConfirmCheckOutCommand CheckOut(ParkingSession session, string? code = null, string? lostReason = null, bool includeDocuments = true) =>
        new(SessionId: session.Id, EntryLicensePlate: Plate, ExitLicensePlate: Plate, AssignedSlot: null, Confidence: 95,
            TotalFeeVnd: null, FullImageBytes: null, FullImageContentType: null, CroppedPlateDataUrl: null,
            ParkingLotId: _lotId, StaffUserId: Guid.NewGuid(), StaffName: "Op", CallerRole: SessionRoles.Staff,
            ExitTicketCode: code, LostTicketReason: lostReason,
            LostTicketDocumentIds: lostReason == null || !includeDocuments ? null : [_documentId]);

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

    /// <summary>Allows a walk-in lost-ticket check-out when its document ids are valid.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task WalkInLostTicket_WithDocuments_LeavesAndRecordsDocumentCount()
    {
        var walkIn = Session();
        _documents.Setup(x => x.GetValidIdsAsync(walkIn.Id, It.IsAny<IReadOnlyCollection<Guid>>(), FixedTimeProvider.DaytimeUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { _documentId });

        await Handler().Handle(CheckOut(walkIn, lostReason: "Reason"), default);

        walkIn.Status.Should().Be(ParkingSessionStatus.Completed);
        walkIn.Notes.Should().Contain("Reason").And.EndWith("(Số ảnh giấy tờ: 1)");
    }

    /// <summary>Requires uploaded identity document ids for a lost-ticket check-out.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task WalkInLostTicket_WithoutDocumentIds_IsRejected()
    {
        var session = Session();
        var act = () => Handler().Handle(CheckOut(session, lostReason: "Reason", includeDocuments: false), default);
        (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(SessionMessages.LostTicketDocumentIdsRequired);
        session.Status.Should().Be(ParkingSessionStatus.Active);
        NothingWasSaved();
    }

    /// <summary>Rejects document ids that belong to another session, are deleted, or have expired.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task WalkInLostTicket_WithUnknownDeletedOrExpiredDocumentId_IsRejected()
    {
        var session = Session();
        _documents.Setup(x => x.GetValidIdsAsync(session.Id, It.IsAny<IReadOnlyCollection<Guid>>(), FixedTimeProvider.DaytimeUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Guid>());
        var act = () => Handler().Handle(CheckOut(session, lostReason: "Reason"), default);
        (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(SessionMessages.LostTicketDocumentIdsInvalid);
        session.Status.Should().Be(ParkingSessionStatus.Active);
        NothingWasSaved();
    }

    /// <summary>Rejects a monthly pass lost-ticket request.</summary>
    [Fact]
    public void MonthlyPass_WithLostTicketReason_IsRejected()
    {
        var session = Session();
        var act = () => ExitTicketCheck.Verify(session, MonthlyPass(), null, "Mất vé");
        act.Should().Throw<BadRequestException>().Which.Message.Should().Be(SessionMessages.MonthlyPassLostTicketNotAllowed);
    }

    /// <summary>Accepts a lost-ticket reason when no monthly booking was found.</summary>
    [Fact]
    public void WalkIn_WithLostTicketReason_IsAccepted()
    {
        ExitTicketCheck.Verify(Session(), null, null, " Mất vé ").Should().Be("Mất vé");
    }

    /// <summary>Treats an unreachable Booking service as a walk-in for lost-ticket handling.</summary>
    [Fact]
    public void BookingUnavailable_WithLostTicketReason_IsAcceptedAsWalkIn()
    {
        ExitTicketCheck.Verify(Session(), null, null, "Mất vé").Should().Be("Mất vé");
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
