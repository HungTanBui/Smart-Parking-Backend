using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Session.Tests.Application.Auditing;

/// <summary>
/// Every gate decision (auto open, failed open, hold, staff check-in, exit) leaves exactly one audit row.
/// </summary>
public class GateAuditTests
{
    private const string Plate = "51K-882.99";
    private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0 };

    private readonly Guid _lotId = Guid.NewGuid();
    private readonly Mock<IVisionPlateRecognizer> _vision = new();
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IParkingLotGrpcGateway> _parking = new();
    private readonly Mock<ISessionImageStorage> _images = new();
    private readonly Mock<IPrepaidBookingLookup> _bookings = new();
    private readonly Mock<IBarrierGateway> _barrier = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly List<AuditEntry> _written = new();
    private readonly List<AuditEntry> _recorded = new();

    public GateAuditTests()
    {
        _audit.Setup(a => a.WriteNowAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback<AuditEntry, CancellationToken>((e, _) => _written.Add(e)).Returns(Task.CompletedTask);
        _audit.Setup(a => a.Record(It.IsAny<AuditEntry>())).Callback<AuditEntry>(_recorded.Add);
        _images.Setup(s => s.UploadAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("sessions/t/img.jpg");
    }

    private RecognizeVehicleCommandHandler Recognizer() => new(
        _vision.Object, _sessions.Object, _parking.Object, _images.Object, _bookings.Object, _barrier.Object,
        new Mock<INotificationSender>().Object, auditTrail: _audit.Object);

    private void SeeCar(double confidence, bool autoAccepted, bool slotFree = true, string? plate = Plate)
    {
        _vision.Setup(v => v.RecognizePlateAsync(It.IsAny<byte[]>(), "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(true, plate, autoAccepted, confidence, "Car", "Sedan", null, null, "OK"));
        _parking.Setup(p => p.CheckSlotAvailabilityAsync(_lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(slotFree, Guid.NewGuid(), "G-A01", 1, _lotId, SessionPricingSnapshot.Default));
        _sessions.Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);
        _bookings.Setup(b => b.FindAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PrepaidBookingInfo?)null);
    }

    private Task<RecognitionResponseDto> RecognizeAtEntry() =>
        Recognizer().Handle(new RecognizeVehicleCommand(Jpeg, "image/jpeg", "checkin", _lotId, Guid.NewGuid()), CancellationToken.None);

    private static string Json(AuditEntry e) => AuditLog.SerializeChanges(e.Before, e.After)!;

    /// <summary>
    /// An entry gate opened on a confident read is audited as a success with the full plate.
    /// </summary>
    /// <returns>The completed task.</returns>
    [Fact]
    public async Task An_auto_opened_entry_gate_is_audited_with_the_full_plate()
    {
        SeeCar(96.5, autoAccepted: true);
        _barrier.Setup(b => b.OpenEntryBarrierAsync(It.IsAny<BarrierOpenCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BarrierOpenResult(true, "Đã mở barrier"));

        await RecognizeAtEntry();

        var entry = _written.Should().ContainSingle().Subject;
        entry.Action.Should().Be(AuditActions.GateEntryOpen);
        entry.Outcome.Should().Be(AuditOutcome.Success);
        entry.LotId.Should().Be(_lotId);
        entry.Reason.Should().Be(nameof(BarrierTriggerReason.HighConfidence));
        Json(entry).Should().Contain(Plate);
    }

    [Fact]
    public async Task A_barrier_that_does_not_answer_is_audited_as_failed()
    {
        SeeCar(96.5, autoAccepted: true);
        _barrier.Setup(b => b.OpenEntryBarrierAsync(It.IsAny<BarrierOpenCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException());

        await RecognizeAtEntry();

        var entry = _written.Should().ContainSingle().Subject;
        entry.Action.Should().Be(AuditActions.GateEntryOpen);
        entry.Outcome.Should().Be(AuditOutcome.Failed);
        entry.ErrorCode.Should().Be("BARRIER_NOT_OPENED");
    }

    [Fact]
    public async Task A_held_vehicle_is_audited_as_denied_with_the_reason()
    {
        SeeCar(70.0, autoAccepted: false);

        await RecognizeAtEntry();

        var entry = _written.Should().ContainSingle().Subject;
        entry.Action.Should().Be(AuditActions.GateEntryHold);
        entry.Outcome.Should().Be(AuditOutcome.Denied);
        entry.Reason.Should().NotBeNullOrWhiteSpace();
        _barrier.Verify(b => b.OpenEntryBarrierAsync(It.IsAny<BarrierOpenCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Frames_without_a_plate_are_not_audited()
    {
        SeeCar(0, autoAccepted: false, plate: null);

        await RecognizeAtEntry();

        _written.Should().BeEmpty();
    }

    /// <summary>
    /// A staff check-in is audited with the full plate in the same save as the session.
    /// </summary>
    /// <returns>The completed task.</returns>
    [Fact]
    public async Task A_staff_check_in_is_audited_in_the_same_save_as_the_session()
    {
        var slotId = Guid.NewGuid();
        _sessions.Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);
        _parking.Setup(g => g.OccupySlotAsync(_lotId, "G-A01", It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "Occupied", slotId, "G-A01", _lotId, SessionPricingSnapshot.Default));
        var recordedBeforeSave = false;
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => recordedBeforeSave = _recorded.Count == 1).ReturnsAsync(1);
        var handler = new ConfirmCheckInCommandHandler(_sessions.Object, _unitOfWork.Object, _images.Object, _parking.Object,
            new Mock<IVehicleGrpcGateway>().Object, new Mock<INotificationSender>().Object,
            NullLogger<ConfirmCheckInCommandHandler>.Instance, auditTrail: _audit.Object);

        await handler.Handle(new ConfirmCheckInCommand(Plate, "G-A01", 80.0, false, Jpeg, "image/jpeg", null,
            ParkingLotId: _lotId, StaffUserId: Guid.NewGuid(), StaffName: "Op"), CancellationToken.None);

        recordedBeforeSave.Should().BeTrue();
        var entry = _recorded.Should().ContainSingle().Subject;
        entry.Action.Should().Be(AuditActions.GateEntryManual);
        entry.LotId.Should().Be(_lotId);
        entry.Reason.Should().Be("StaffConfirmed");
        Json(entry).Should().Contain("G-A01").And.Contain(Plate);
    }

    /// <summary>
    /// A confirmed checkout audits the exit gate with the full plate before the save.
    /// </summary>
    /// <returns>The completed task.</returns>
    [Fact]
    public async Task A_confirmed_checkout_audits_the_exit_gate_before_saving()
    {
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(), parkingLotId: _lotId, slotId: Guid.NewGuid(), slotCode: "G-A01",
            entryLicensePlate: Plate, entryFullImagePath: "f.jpg", entryCroppedPlatePath: "p.jpg", entryConfidence: 95,
            entryAutoAccepted: true, pricing: SessionPricingSnapshot.Default, entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-60));
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        var recordedBeforeSave = false;
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => recordedBeforeSave = _recorded.Any(e => e.Action == AuditActions.GateExitOpen)).ReturnsAsync(1);
        var handler = new ConfirmCheckOutCommandHandler(_sessions.Object, _unitOfWork.Object, _images.Object, _parking.Object,
            new Mock<INotificationSender>().Object, NullLogger<ConfirmCheckOutCommandHandler>.Instance, FixedTimeProvider.Daytime,
            auditTrail: _audit.Object);

        await handler.Handle(new ConfirmCheckOutCommand(session.Id, Plate, Plate, "G-A01", 95, null, Jpeg, "image/jpeg", null,
            ParkingLotId: _lotId, StaffUserId: Guid.NewGuid(), StaffName: "Op", CallerRole: SessionRoles.Staff,
            ExitTicketCode: session.SessionCode), CancellationToken.None);

        recordedBeforeSave.Should().BeTrue();
        var entry = _recorded.Should().ContainSingle(e => e.Action == AuditActions.GateExitOpen).Subject;
        entry.LotId.Should().Be(_lotId);
        Json(entry).Should().Contain("feeVnd").And.Contain(Plate);
    }
}
