using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Application.Features.Sessions.Queries.LookupBookingForCheckIn;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// US-5.1: the entry gate matches the plate with the lot's bookings and monthly passes, parks a booked vehicle in its
/// slot, tells the staff why a plate has no booking it can use, and a monthly pass covers every stay until it ends.
/// </summary>
public class EntryBookingCheckTests
{
    private readonly Mock<IVisionPlateRecognizer> _vision = new();
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLot = new();
    private readonly Mock<ISessionImageStorage> _images = new();
    private readonly Mock<IPrepaidBookingLookup> _bookings = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IVehicleGrpcGateway> _vehicles = new();
    private readonly Mock<INotificationSender> _notifications = new();
    private readonly Guid _lotId = Guid.NewGuid();
    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF];

    /// <summary>
    /// A monthly pass of plate 51K-882.99.
    /// </summary>
    /// <param name="validUntilUtc">When it ends.</param>
    /// <param name="slotCode">Its booked slot.</param>
    /// <returns>The pass.</returns>
    private static PrepaidBookingInfo Pass(DateTime validUntilUtc, string? slotCode = "B-07") =>
        new(Guid.NewGuid(), "RES-PASS", 1_200_000, Guid.NewGuid(), SlotCode: slotCode, BookingType: "Monthly", EndTimeUtc: validUntilUtc);

    // ---- Fee of a pass holder ----

    [Fact]
    public void MonthlyPassFee_IsFreeWhileInForce_AndChargesOnlyTheTimeAfterItEnds()
    {
        var entry = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
        var exit = entry.AddHours(5);
        var pricing = SessionPricingSnapshot.Default;

        MonthlyPassFee.Owed(entry, exit, Pass(exit.AddDays(1)), pricing).Should().Be(0);
        MonthlyPassFee.Owed(entry, exit, Pass(exit), pricing).Should().Be(0, "leaving at the moment the pass ends is still covered");
        MonthlyPassFee.Owed(entry, exit, Pass(entry.AddHours(2)), pricing)
            .Should().Be(SessionFeeCalculator.Calculate(entry.AddHours(2), exit, pricing).FeeVnd).And.BePositive();
        MonthlyPassFee.Owed(entry, exit, Pass(entry.AddHours(-1)), pricing)
            .Should().Be(SessionFeeCalculator.Calculate(entry, exit, pricing).FeeVnd, "a pass that ended before entry covers nothing");
        MonthlyPassFee.Owed(entry, exit, Pass(exit) with { EndTimeUtc = null }, pricing).Should().Be(0);
    }

    [Fact]
    public void MonthlyPassFee_Note_SaysTheStayIsFree_OrWhatWasChargedAfterTheEnd_InVietnamTime()
    {
        var pass = Pass(new DateTime(2026, 12, 19, 3, 0, 0, DateTimeKind.Utc));

        // Amounts follow the server culture (like the prepaid note), so only the wording is checked.
        MonthlyPassFee.Note(pass, 40_000, 0).Should().StartWith("Vé tháng RES-PASS (hạn đến 10:00 19/12/2026): miễn phí lượt gửi này (phí theo giờ 40");
        MonthlyPassFee.Note(pass, 40_000, 10_000).Should().StartWith("Vé tháng RES-PASS hết hạn lúc 10:00 19/12/2026: thu 10")
            .And.Contain("cho phần gửi sau khi hết hạn");
        MonthlyPassFee.Note(pass with { EndTimeUtc = null }, 40_000, 0).Should().StartWith("Vé tháng RES-PASS: miễn phí lượt gửi này");
    }

    // ---- Entry gate (recognition) ----

    private RecognizeVehicleCommandHandler Recognizer() =>
        new(_vision.Object, _sessions.Object, _parkingLot.Object, _images.Object, _bookings.Object);

    /// <summary>
    /// The camera reads 51K-882.99 at 96.5 % and slot G-A01 is free.
    /// </summary>
    private void ArrangeEntry()
    {
        _vision.Setup(v => v.RecognizePlateAsync(Image, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "OK"));
        _parkingLot.Setup(p => p.CheckSlotAvailabilityAsync(_lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(true, Guid.NewGuid(), "G-A01", 1, _lotId, SessionPricingSnapshot.Default));
    }

    [Fact]
    public async Task Entry_WithAPass_SuggestsTheBookedSlot_AndShowsThePass()
    {
        ArrangeEntry();
        var until = DateTime.UtcNow.AddDays(20);
        _bookings.Setup(b => b.FindAsync("51K-882.99", _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(Pass(until));

        var result = await Recognizer().Handle(new RecognizeVehicleCommand(Image, "image/jpeg", "checkin", _lotId, null), default);

        result.AssignedSlot.Should().Be("B-07");
        result.Status.Should().Be("valid");
        result.Booking.Should().Be(new EntryBookingDto("RES-PASS", "Monthly", "B-07", until));
        result.BookingMessage.Should().BeNull();
        _bookings.Verify(b => b.ExplainNoBookingAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Entry_WithAnHourlyBookingWithoutSlotCode_KeepsTheFreeSlot()
    {
        ArrangeEntry();
        _bookings.Setup(b => b.FindAsync("51K-882.99", _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(Guid.NewGuid(), "RES-1", 30_000));

        var result = await Recognizer().Handle(new RecognizeVehicleCommand(Image, "image/jpeg", "checkin", _lotId, null), default);

        result.AssignedSlot.Should().Be("G-A01");
        result.Booking!.BookingType.Should().Be("Hourly");
    }

    /// <summary>Checks that check-in suppresses expired booking notices while preserving relevant warnings.</summary>
    /// <param name="code">Reason code from Booking Service.</param>
    /// <param name="message">Booking Service message.</param>
    /// <param name="expected">Message shown to staff.</param>
    [Theory]
    [InlineData("ENDED", "Đặt chỗ RES-OLD đã hết giờ.", null)]
    [InlineData("", "Vé tháng RES-OLD đã hết hạn lúc 10:00 18/11/2026.", null)]
    [InlineData("NOT_PAID", "Đặt chỗ chưa được thanh toán.", "Đặt chỗ chưa được thanh toán.")]
    [InlineData("", "", null)]
    [InlineData("", null, null)]
    public async Task Entry_WithoutABooking_OnlyShowsRelevantWarnings(string code, string? message, string? expected)
    {
        ArrangeEntry();
        _bookings.Setup(b => b.FindAsync("51K-882.99", _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync((PrepaidBookingInfo?)null);
        _bookings.Setup(b => b.ExplainNoBookingDetailAsync("51K-882.99", _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(string.IsNullOrEmpty(message) ? null : new NoBookingExplanation(code, message));

        var result = await Recognizer().Handle(new RecognizeVehicleCommand(Image, "image/jpeg", "checkin", _lotId, null), default);

        result.Booking.Should().BeNull();
        result.BookingMessage.Should().Be(expected);
        result.BookingWarningCode.Should().BeNull();
        result.AssignedSlot.Should().Be("G-A01");
        result.Status.Should().Be("valid", "a confident walk-in may still enter");
    }

    /// <summary>Checks that typing a plate also skips the expired booking and falls back to walk-in.</summary>
    [Fact]
    public async Task LookupBookingForCheckIn_WhenBookingEnded_DoesNotReturnWarning()
    {
        _bookings.Setup(b => b.ExplainNoBookingDetailAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NoBookingExplanation("ENDED", "Đặt chỗ đã hết giờ."));
        var handler = new LookupBookingForCheckInQueryHandler(_bookings.Object, _sessions.Object, _parkingLot.Object);

        var result = await handler.Handle(new LookupBookingForCheckInQuery("51K88299", _lotId), default);

        result.HasActiveBooking.Should().BeFalse();
        result.BookingWarningCode.Should().BeNull();
        result.BookingMessage.Should().BeNull();
    }

    [Fact]
    public async Task Entry_WithTooEarlyBooking_FlagsWarning_AndDoesNotAutoOpenBarrierOrCreateGuestSession()
    {
        ArrangeEntry();
        const string earlyMsg = "Đặt chỗ RES-EARLY bắt đầu lúc 18:00 23/11/2026; xe chỉ được vào sớm tối đa 15 phút.";
        var earlyResId = Guid.NewGuid();
        var earlySlotId = Guid.NewGuid();
        _bookings.Setup(b => b.FindAsync("51K-882.99", _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync((PrepaidBookingInfo?)null);
        _bookings.Setup(b => b.ExplainNoBookingDetailAsync("51K-882.99", _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NoBookingExplanation("TOO_EARLY", earlyMsg, earlyResId, "RES-EARLY", earlySlotId, "B-03", "Hourly"));

        var barrier = new Mock<IBarrierGateway>();
        var handler = new RecognizeVehicleCommandHandler(
            _vision.Object, _sessions.Object, _parkingLot.Object, _images.Object,
            _bookings.Object, barrier.Object, _notifications.Object, _unitOfWork.Object, _vehicles.Object);

        var result = await handler.Handle(new RecognizeVehicleCommand(Image, "image/jpeg", "checkin", _lotId, Guid.NewGuid()), default);

        result.BookingWarningCode.Should().Be("TOO_EARLY");
        result.BookingMessage.Should().Be(earlyMsg);
        result.TicketType.Should().Be("Đặt trước");
        result.AssignedSlot.Should().Be("B-03");
        result.ReservationId.Should().Be(earlyResId);
        result.Booking.Should().NotBeNull();
        result.Booking!.ReservedSlot.Should().Be("B-03");
        result.Status.Should().Be("needs_review");
        result.BarrierOpened.Should().BeFalse();
        result.SessionId.Should().BeNull();
        barrier.Verify(b => b.OpenEntryBarrierAsync(It.IsAny<BarrierOpenCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _parkingLot.Verify(p => p.OccupySlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LookupBookingForCheckIn_WithTooEarlyBooking_ReturnsWarningAndMessage()
    {
        const string earlyMsg = "Đặt chỗ RES-EARLY bắt đầu lúc 18:00 23/11/2026; xe chỉ được vào sớm tối đa 15 phút.";
        var earlyResId = Guid.NewGuid();
        _bookings.Setup(b => b.FindAsync("51K-882.99", _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync((PrepaidBookingInfo?)null);
        _bookings.Setup(b => b.ExplainNoBookingDetailAsync("51K-882.99", _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NoBookingExplanation("TOO_EARLY", earlyMsg, earlyResId, "RES-EARLY", Guid.NewGuid(), "B-03", "Hourly"));

        var handler = new LookupBookingForCheckInQueryHandler(_bookings.Object, _sessions.Object, _parkingLot.Object);
        var result = await handler.Handle(new LookupBookingForCheckInQuery("51k88299", _lotId), default);

        result.HasActiveBooking.Should().BeFalse();
        result.BookingWarningCode.Should().Be("TOO_EARLY");
        result.BookingMessage.Should().Be(earlyMsg);
        result.TicketType.Should().Be("Đặt trước");
        result.SlotCode.Should().Be("B-03");
        result.ReservationId.Should().Be(earlyResId);
    }

    [Fact]
    public async Task Exit_OfAPassHolder_EstimatesNothingWhileThePassIsInForce()
    {
        var session = Session(DateTime.UtcNow.AddHours(-3));
        _vision.Setup(v => v.RecognizePlateAsync(Image, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "OK"));
        _sessions.Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _bookings.Setup(b => b.FindForStayAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Pass(DateTime.UtcNow.AddDays(3)));

        var result = await Recognizer().Handle(new RecognizeVehicleCommand(Image, "image/jpeg", "checkout", _lotId, null), default);

        result.EstimatedFee.Should().Be(0);
    }

    // ---- Check-in and check-out of a pass holder ----

    /// <summary>
    /// An active stay of 51K-882.99 in slot B-07.
    /// </summary>
    /// <param name="entryUtc">Entry time.</param>
    /// <returns>The session.</returns>
    private ParkingSession Session(DateTime entryUtc) => ParkingSession.CreateCheckIn(
        id: Guid.NewGuid(), parkingLotId: _lotId, slotId: Guid.NewGuid(), slotCode: "B-07",
        entryLicensePlate: "51K-882.99", entryFullImagePath: "p", entryCroppedPlatePath: "p",
        entryConfidence: 96, entryAutoAccepted: true, pricing: SessionPricingSnapshot.Default, entryTimeUtc: entryUtc);

    [Fact]
    public async Task CheckIn_WithAPass_IsNotLinked_AndKeepsThePassSlotHeld()
    {
        ParkingSession? saved = null;
        _sessions.Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>())).ReturnsAsync((ParkingSession?)null);
        _sessions.Setup(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()))
            .Callback<ParkingSession, CancellationToken>((s, _) => saved = s).Returns(Task.CompletedTask);
        _parkingLot.Setup(g => g.OccupySlotAsync(_lotId, "G-A01", It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "Occupied", Guid.NewGuid(), "G-A01", _lotId, SessionPricingSnapshot.Default));
        _bookings.Setup(p => p.FindAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Pass(DateTime.UtcNow.AddDays(10)));
        var handler = new ConfirmCheckInCommandHandler(_sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object,
            _vehicles.Object, _notifications.Object, NullLogger<ConfirmCheckInCommandHandler>.Instance, _bookings.Object);

        await handler.Handle(new ConfirmCheckInCommand(LicensePlate: "51K-882.99", AssignedSlot: "G-A01", Confidence: 96, AutoAccepted: true,
            FullImageBytes: null, FullImageContentType: null, CroppedPlateDataUrl: null, BodyType: null,
            ParkingLotId: _lotId, StaffUserId: Guid.NewGuid(), StaffName: "Staff"), default);

        saved!.ReservationId.Should().BeNull("every stay of the month can use the pass");
        _sessions.Verify(r => r.ExistsByReservationIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _parkingLot.Verify(g => g.ReleaseSlotHoldAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Checks a pass holder out at the fixed daytime clock.
    /// </summary>
    /// <param name="session">The stay.</param>
    /// <param name="pass">The pass found for it.</param>
    /// <returns>The fee charged.</returns>
    private async Task<long> CheckOutAsync(ParkingSession session, PrepaidBookingInfo pass)
    {
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _bookings.Setup(p => p.FindForStayAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(pass);
        var handler = new ConfirmCheckOutCommandHandler(_sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object,
            _notifications.Object, NullLogger<ConfirmCheckOutCommandHandler>.Instance, FixedTimeProvider.Daytime, _bookings.Object);
        var result = await handler.Handle(new ConfirmCheckOutCommand(
            SessionId: session.Id, EntryLicensePlate: "51K-882.99", ExitLicensePlate: "51K-882.99", AssignedSlot: "B-07",
            Confidence: 95, TotalFeeVnd: null, FullImageBytes: null, FullImageContentType: null, CroppedPlateDataUrl: null,
            ParkingLotId: _lotId, CallerRole: "Staff", FeeOverrideReason: null, ExitTicketCode: pass.ReservationCode), default);
        return result.TotalFeeVnd;
    }

    [Fact]
    public async Task CheckOut_WithAPassInForce_IsFree_AndTheStaysKeepComing()
    {
        var first = Session(FixedTimeProvider.DaytimeUtc.AddHours(-3));
        var second = Session(FixedTimeProvider.DaytimeUtc.AddHours(-1));
        var pass = Pass(FixedTimeProvider.DaytimeUtc.AddDays(5));

        (await CheckOutAsync(first, pass)).Should().Be(0);
        (await CheckOutAsync(second, pass)).Should().Be(0);

        first.Notes.Should().Contain("Vé tháng RES-PASS").And.Contain("miễn phí");
        _bookings.Verify(p => p.CompleteReservationAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CheckOut_AfterThePassEnds_ChargesOnlyTheTimeAfterTheEnd()
    {
        var session = Session(FixedTimeProvider.DaytimeUtc.AddHours(-5));
        var endedAt = FixedTimeProvider.DaytimeUtc.AddHours(-3);

        var fee = await CheckOutAsync(session, Pass(endedAt));

        fee.Should().Be(SessionFeeCalculator.Calculate(endedAt, FixedTimeProvider.DaytimeUtc, SessionPricingSnapshot.Default).FeeVnd);
        fee.Should().BeLessThan(session.CalculateFeeAt(FixedTimeProvider.DaytimeUtc).FeeVnd);
        session.Notes.Should().Contain("hết hạn");
        _bookings.Verify(p => p.CompleteReservationAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---- Booking gRPC client ----

    private static AsyncUnaryCall<T> Call<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    [Fact]
    public async Task Lookup_ReadsTheBookingType_EndAndSlot()
    {
        var client = new Mock<BookingGrpc.BookingGrpcClient>();
        client.Setup(x => x.CheckActiveBookingForCheckInAsync(It.IsAny<CheckActiveBookingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new CheckActiveBookingResponse
            {
                HasActiveBooking = true, ReservationId = Guid.NewGuid().ToString(), ReservationCode = "RES-PASS", SlotCode = "B-07",
                BookingType = "Monthly", EndTime = "2026-12-19T03:00:00.0000000Z", TotalAmount = 1_200_000
            }));
        var lookup = new PrepaidBookingGrpcLookup(client.Object, NullLogger<PrepaidBookingGrpcLookup>.Instance);

        var pass = await lookup.FindAsync("51K-882.99", Guid.NewGuid(), DateTime.UtcNow);

        pass!.IsMonthly.Should().BeTrue();
        pass.SlotCode.Should().Be("B-07");
        pass.EndTimeUtc.Should().Be(new DateTime(2026, 12, 19, 3, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Lookup_Explain_ReturnsTheMessage_OrNullWhenEmptyFailingOrNotAsked()
    {
        var client = new Mock<BookingGrpc.BookingGrpcClient>();
        var lotId = Guid.NewGuid();
        client.SetupSequence(x => x.ExplainNoBookingForEntryAsync(It.Is<CheckActiveBookingRequest>(r => r.ParkingLotId == lotId.ToString()),
                It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new ExplainNoBookingResponse { Reason = "OTHER_LOT", Message = "Xe có đặt chỗ ở bãi khác." }))
            .Returns(Call(new ExplainNoBookingResponse()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "down")));
        var lookup = new PrepaidBookingGrpcLookup(client.Object, NullLogger<PrepaidBookingGrpcLookup>.Instance);

        (await lookup.ExplainNoBookingAsync("51K-882.99", lotId, DateTime.UtcNow)).Should().Be("Xe có đặt chỗ ở bãi khác.");
        (await lookup.ExplainNoBookingAsync("51K-882.99", lotId, DateTime.UtcNow)).Should().BeNull();
        (await lookup.ExplainNoBookingAsync("51K-882.99", lotId, DateTime.UtcNow)).Should().BeNull();
        (await lookup.ExplainNoBookingAsync(" ", lotId, DateTime.UtcNow)).Should().BeNull();
        (await lookup.ExplainNoBookingAsync("51K-882.99", Guid.Empty, DateTime.UtcNow)).Should().BeNull();
        client.Verify(x => x.ExplainNoBookingForEntryAsync(It.IsAny<CheckActiveBookingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }
}
