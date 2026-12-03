using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Unit tests verifying automatic session payment recording on check-out and outbox retries.
/// </summary>
public class ConfirmCheckOutAutoPaymentTests
{
    private readonly Mock<IParkingSessionRepository> _sessionsMock = new();
    private readonly Mock<ICheckoutSyncTaskRepository> _syncTasksMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ISessionImageStorage> _imageStorageMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLotGatewayMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly Mock<IPrepaidBookingLookup> _prepaidBookingsMock = new();
    private readonly Mock<ISessionPaymentGateway> _paymentGatewayMock = new();

    private static ParkingSession CreateActiveSession(int parkedMinutes = 60, Guid? reservationId = null, string? vehicleId = null) =>
        ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "A-01",
            entryLicensePlate: "51H-123.45",
            entryFullImagePath: "sessions/in.jpg",
            entryCroppedPlatePath: null,
            entryConfidence: 96.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            registeredVehicleId: vehicleId,
            ownerUserId: Guid.NewGuid(),
            reservationId: reservationId,
            entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-parkedMinutes));

    private ConfirmCheckOutCommandHandler CreateHandler() => new(
        _sessionsMock.Object,
        _unitOfWorkMock.Object,
        _imageStorageMock.Object,
        _parkingLotGatewayMock.Object,
        _notificationsMock.Object,
        NullLogger<ConfirmCheckOutCommandHandler>.Instance,
        FixedTimeProvider.Daytime,
        _prepaidBookingsMock.Object,
        _syncTasksMock.Object,
        null,
        _paymentGatewayMock.Object);

    /// <summary>
    /// Verifies non-zero walk-in check-outs auto-record a PaymentTransaction and mark the outbox completed.
    /// </summary>
    [Fact]
    public async Task Handle_WhenTotalFeePositive_ShouldRecordSessionCashPaymentAndCompleteSyncTask()
    {
        var session = CreateActiveSession(parkedMinutes: 60);
        CheckoutSyncTask? createdTask = null;

        _sessionsMock.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _prepaidBookingsMock
            .Setup(b => b.LookupForStayAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound));
        _syncTasksMock
            .Setup(t => t.AddAsync(It.IsAny<CheckoutSyncTask>(), It.IsAny<CancellationToken>()))
            .Callback<CheckoutSyncTask, CancellationToken>((t, _) => createdTask = t)
            .Returns(Task.CompletedTask);
        _paymentGatewayMock
            .Setup(p => p.RecordSessionCashPaymentSafeAsync(
                session.Id,
                session.ParkingLotId,
                30_000,
                It.IsAny<Guid?>(),
                session.OwnerUserId,
                "51H-123.45",
                FixedTimeProvider.DaytimeUtc,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(SessionPaymentRecordResult.Recorded());

        var result = await CreateHandler().Handle(
            new ConfirmCheckOutCommand(
                SessionId: session.Id,
                EntryLicensePlate: "51H-123.45",
                ExitLicensePlate: "51H-123.45",
                AssignedSlot: "A-01",
                Confidence: 95.0,
                TotalFeeVnd: null,
                FullImageBytes: null,
                FullImageContentType: null,
                CroppedPlateDataUrl: null,
                ParkingLotId: session.ParkingLotId,
                StaffUserId: Guid.NewGuid(),
                StaffName: "Staff",
                ExitTicketCode: session.SessionCode),
            CancellationToken.None);

        result.TotalFeeVnd.Should().Be(30_000);
        _paymentGatewayMock.Verify(
            p => p.RecordSessionCashPaymentSafeAsync(
                session.Id, session.ParkingLotId, 30_000, It.IsAny<Guid?>(), session.OwnerUserId, "51H-123.45", FixedTimeProvider.DaytimeUtc, It.IsAny<CancellationToken>()),
            Times.Once);
        createdTask.Should().NotBeNull();
        createdTask!.PaymentRecorded.Should().BeTrue();
        createdTask.IsFullySynced.Should().BeTrue();
    }

    /// <summary>Verifies the wallet result is persisted and returned only after Payment confirms it.</summary>
    [Fact]
    public async Task Handle_WhenPaymentConfirmsWallet_ShouldReturnWalletStatus()
    {
        var session = CreateActiveSession(vehicleId: "veh-51h-12345");
        _sessionsMock.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _prepaidBookingsMock
            .Setup(b => b.LookupForStayAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound));
        _paymentGatewayMock.Setup(p => p.HasVehicleAutoPayConsentAsync(session, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _paymentGatewayMock.Setup(p => p.RecordRegisteredSessionPaymentAsync(session, It.IsAny<CancellationToken>()))
            .Callback(() => session.CheckoutPaymentStatus.Should().Be("Pending"))
            .ReturnsAsync(SessionPaymentRecordResult.Recorded(paidWithWallet: true));

        var result = await CreateHandler().Handle(new ConfirmCheckOutCommand(
            SessionId: session.Id, EntryLicensePlate: "51H-123.45", ExitLicensePlate: "51H-123.45",
            AssignedSlot: "A-01", Confidence: 95.0, TotalFeeVnd: null, FullImageBytes: null,
            FullImageContentType: null, CroppedPlateDataUrl: null, ParkingLotId: session.ParkingLotId,
            StaffUserId: Guid.NewGuid(), StaffName: "Staff", ExitTicketCode: session.SessionCode), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(30_000);
        result.CheckoutPaymentStatus.Should().Be("Wallet");
        session.CheckoutPaymentStatus.Should().Be("Wallet");
    }

    /// <summary>
    /// Verifies grace-period or fully covered check-outs with 0 VND skip calling Payment Service.
    /// </summary>
    [Fact]
    public async Task Handle_WhenTotalFeeIsZero_ShouldSkipPaymentGateway()
    {
        var session = CreateActiveSession(parkedMinutes: 5);
        CheckoutSyncTask? createdTask = null;

        _sessionsMock.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _syncTasksMock
            .Setup(t => t.AddAsync(It.IsAny<CheckoutSyncTask>(), It.IsAny<CancellationToken>()))
            .Callback<CheckoutSyncTask, CancellationToken>((t, _) => createdTask = t)
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(
            new ConfirmCheckOutCommand(
                SessionId: session.Id,
                EntryLicensePlate: "51H-123.45",
                ExitLicensePlate: "51H-123.45",
                AssignedSlot: "A-01",
                Confidence: 95.0,
                TotalFeeVnd: null,
                FullImageBytes: null,
                FullImageContentType: null,
                CroppedPlateDataUrl: null,
                ParkingLotId: session.ParkingLotId,
                StaffUserId: Guid.NewGuid(),
                StaffName: "Staff",
                ExitTicketCode: session.SessionCode),
            CancellationToken.None);

        result.TotalFeeVnd.Should().Be(0);
        _paymentGatewayMock.Verify(
            p => p.RecordSessionCashPaymentSafeAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Never);
        createdTask.Should().NotBeNull();
        createdTask!.NeedsPaymentRecording.Should().BeFalse();
        createdTask.IsFullySynced.Should().BeTrue();
    }

    /// <summary>
    /// Verifies a transient Payment failure keeps the check-out successful and schedules outbox retry.
    /// </summary>
    [Fact]
    public async Task Handle_WhenPaymentGatewayTransientlyFails_ShouldRetainOutboxTaskForRetry()
    {
        var session = CreateActiveSession(parkedMinutes: 60);
        CheckoutSyncTask? createdTask = null;

        _sessionsMock.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _prepaidBookingsMock
            .Setup(b => b.LookupForStayAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound));
        _syncTasksMock
            .Setup(t => t.AddAsync(It.IsAny<CheckoutSyncTask>(), It.IsAny<CancellationToken>()))
            .Callback<CheckoutSyncTask, CancellationToken>((t, _) => createdTask = t)
            .Returns(Task.CompletedTask);
        _paymentGatewayMock
            .Setup(p => p.RecordSessionCashPaymentSafeAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SessionPaymentRecordResult.TransientFailure("Payment temporarily unavailable"));

        var result = await CreateHandler().Handle(
            new ConfirmCheckOutCommand(
                SessionId: session.Id,
                EntryLicensePlate: "51H-123.45",
                ExitLicensePlate: "51H-123.45",
                AssignedSlot: "A-01",
                Confidence: 95.0,
                TotalFeeVnd: null,
                FullImageBytes: null,
                FullImageContentType: null,
                CroppedPlateDataUrl: null,
                ParkingLotId: session.ParkingLotId,
                StaffUserId: Guid.NewGuid(),
                StaffName: "Staff",
                ExitTicketCode: session.SessionCode),
            CancellationToken.None);

        result.TotalFeeVnd.Should().Be(30_000);
        createdTask.Should().NotBeNull();
        createdTask!.NeedsPaymentRecording.Should().BeTrue();
        createdTask.PaymentRecorded.Should().BeFalse();
        createdTask.IsFullySynced.Should().BeFalse();
        createdTask.RetryCount.Should().Be(1);
    }

    /// <summary>
    /// Verifies CheckoutSyncProcessor records session fee after deferred Booking reconciliation finishes or skips if 0 VND.
    /// </summary>
    [Fact]
    public async Task Processor_WhenDeferredFeeReconcilesToPositive_ShouldRecordPaymentAndCompleteTask()
    {
        var session = CreateActiveSession(parkedMinutes: 60);
        session.CompleteCheckOut(
            exitLicensePlate: "51H-123.45",
            exitFullImagePath: null,
            exitCroppedPlatePath: null,
            exitConfidence: 95.0,
            checkOutStaffId: Guid.NewGuid(),
            checkOutStaffName: "Staff",
            exitTimeUtc: FixedTimeProvider.DaytimeUtc,
            overriddenFeeVnd: null,
            notes: null,
            feePendingReconciliation: true);
        session.MarkSlotReleased();

        var task = CheckoutSyncTask.Create(
            sessionId: session.Id,
            parkingLotId: session.ParkingLotId,
            slotId: session.SlotId,
            slotCode: session.SlotCode,
            entryLicensePlate: session.EntryLicensePlate,
            reservationId: null,
            needsFeeReconciliation: true,
            needsSlotRelease: false,
            needsBookingCompletion: true,
            createdAtUtc: FixedTimeProvider.DaytimeUtc,
            needsPaymentRecording: true);

        _syncTasksMock.Setup(t => t.GetDueTasksAsync(FixedTimeProvider.DaytimeUtc, 25, It.IsAny<CancellationToken>())).ReturnsAsync(new[] { task });
        _sessionsMock.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _prepaidBookingsMock
            .Setup(b => b.LookupForStayAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound));
        _paymentGatewayMock
            .Setup(p => p.RecordSessionCashPaymentSafeAsync(
                session.Id, session.ParkingLotId, 30_000, session.CheckOutStaffId, session.OwnerUserId, "51H-123.45", FixedTimeProvider.DaytimeUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SessionPaymentRecordResult.Recorded());

        var processor = new CheckoutSyncProcessor(
            _syncTasksMock.Object,
            _sessionsMock.Object,
            _parkingLotGatewayMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object,
            NullLogger<CheckoutSyncProcessor>.Instance,
            _prepaidBookingsMock.Object,
            FixedTimeProvider.Daytime,
            _paymentGatewayMock.Object);

        var synced = await processor.ProcessDueTasksAsync(25, CancellationToken.None);

        synced.Should().Be(1);
        task.FeeReconciled.Should().BeTrue();
        task.PaymentRecorded.Should().BeTrue();
        task.IsFullySynced.Should().BeTrue();
    }
}
