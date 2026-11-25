using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Session.Tests.Application;

/// <summary>
/// Tests covering check-out prepaid evidence resolution, offline fee pending reconciliation,
/// monthly pass preservation, and retryable outbox synchronization across Booking and Parking.
/// </summary>
public class CheckoutPrepaidAndOutboxSyncTests
{
    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;
        public void SetUtcNow(DateTimeOffset value) => _utcNow = value;
        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private static AsyncUnaryCall<T> Call<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    private static ParkingSession CreateSession(
        DateTime entryTimeUtc,
        Guid? reservationId = null,
        Guid? ownerUserId = null,
        string plate = "51A-123.45")
    {
        return ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "A01",
            entryLicensePlate: plate,
            entryFullImagePath: "sessions/e.jpg",
            entryCroppedPlatePath: "sessions/ec.jpg",
            entryConfidence: 96.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            ownerUserId: ownerUserId,
            entryTimeUtc: entryTimeUtc,
            reservationId: reservationId);
    }

    /// <summary>
    /// Builds a valid <see cref="ConfirmCheckOutCommand"/> for the given session, including the walk-in exit ticket code when unlinked.
    /// </summary>
    /// <param name="s">The active parking session to check out.</param>
    /// <returns>A populated <see cref="ConfirmCheckOutCommand"/>.</returns>
    private static ConfirmCheckOutCommand MakeCheckOutCmd(ParkingSession s) =>
        new(
            SessionId: s.Id,
            EntryLicensePlate: s.EntryLicensePlate,
            ExitLicensePlate: s.EntryLicensePlate,
            AssignedSlot: s.SlotCode,
            Confidence: 96.0,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: s.ParkingLotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff",
            ExitTicketCode: s.ReservationId == null ? s.SessionCode : null);

    /// <summary>
    /// Verifies that a linked session queries Booking by its linked <see cref="ParkingSession.ReservationId"/> first
    /// rather than relying solely on plate lookup, and handles grace-period monthly passes without completing them.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckOut_LinkedMonthlyInGracePeriod_DoesNotCompleteSubscription()
    {
        var t0 = new DateTimeOffset(2026, 11, 23, 8, 0, 0, TimeSpan.Zero);
        var clock = new MutableTimeProvider(t0);
        var subId = Guid.NewGuid();
        var session = CreateSession(t0.UtcDateTime.AddMinutes(-5), reservationId: subId);

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        var uow = new Mock<IUnitOfWork>();
        var images = new Mock<ISessionImageStorage>();
        var parking = new Mock<IParkingLotGrpcGateway>();
        parking.Setup(p => p.ReleaseSlotForPlateAsync(session.SlotId, session.SlotCode, session.ParkingLotId, session.Id, session.EntryLicensePlate, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleaseSlotResult(true, "OK"));
        var notifications = new Mock<INotificationSender>();
        var bookingLookup = new Mock<IPrepaidBookingLookup>();
        var syncRepo = new Mock<ICheckoutSyncTaskRepository>();

        bookingLookup.Setup(b => b.LookupByReservationIdAsync(subId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(
                PrepaidLookupStatus.Found,
                new PrepaidBookingInfo(subId, "SUB-001", 1_500_000, BookingType: "Monthly", StartTimeUtc: t0.UtcDateTime.AddDays(-5), EndTimeUtc: t0.UtcDateTime.AddDays(25))));

        var handler = new ConfirmCheckOutCommandHandler(
            sessionRepo.Object, uow.Object, images.Object, parking.Object,
            notifications.Object, NullLogger<ConfirmCheckOutCommandHandler>.Instance, clock,
            bookingLookup.Object, syncRepo.Object);

        var dto = await handler.Handle(MakeCheckOutCmd(session), CancellationToken.None);

        dto.TotalFeeVnd.Should().Be(0);
        dto.BookingCompleted.Should().BeTrue();
        dto.SlotReleased.Should().BeTrue();
        bookingLookup.Verify(b => b.CompleteReservationWithOutcomeAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        bookingLookup.Verify(b => b.CompleteReservationAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that an active linked monthly pass covers an entire stay cleanly while expired monthly pass charges only time after expiry.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckOut_LinkedMonthlyPass_CoversInForceAndChargesOnlyPostExpiryOverage()
    {
        var exitTime = new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
        var clock = new MutableTimeProvider(exitTime);
        var passId = Guid.NewGuid();
        // Entered at 09:00, pass ended at 10:00, exited at 12:00 => 120 mins post-expiry => 30,000 + 10,000 = 40,000 VND (instead of 50,000 for 3h).
        var session = CreateSession(exitTime.UtcDateTime.AddHours(-3), reservationId: passId);

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        var uow = new Mock<IUnitOfWork>();
        var images = new Mock<ISessionImageStorage>();
        var parking = new Mock<IParkingLotGrpcGateway>();
        parking.Setup(p => p.ReleaseSlotForPlateAsync(session.SlotId, session.SlotCode, session.ParkingLotId, session.Id, session.EntryLicensePlate, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleaseSlotResult(true, "OK"));
        var notifications = new Mock<INotificationSender>();
        var bookingLookup = new Mock<IPrepaidBookingLookup>();
        var syncRepo = new Mock<ICheckoutSyncTaskRepository>();

        bookingLookup.Setup(b => b.LookupByReservationIdAsync(passId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(
                PrepaidLookupStatus.Found,
                new PrepaidBookingInfo(passId, "SUB-EXP", 1_500_000, BookingType: "Monthly",
                    StartTimeUtc: exitTime.UtcDateTime.AddDays(-30),
                    EndTimeUtc: exitTime.UtcDateTime.AddHours(-2))));

        var handler = new ConfirmCheckOutCommandHandler(
            sessionRepo.Object, uow.Object, images.Object, parking.Object,
            notifications.Object, NullLogger<ConfirmCheckOutCommandHandler>.Instance, clock,
            bookingLookup.Object, syncRepo.Object);

        var dto = await handler.Handle(MakeCheckOutCmd(session), CancellationToken.None);

        dto.TotalFeeVnd.Should().Be(40_000);
        bookingLookup.Verify(b => b.CompleteReservationWithOutcomeAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that when Booking is unreachable during check-out:
    /// 1) Original <see cref="ParkingSession.ExitTimeUtc"/> is preserved, fee is deferred (<see cref="ParkingSession.FeePendingReconciliation"/>), and no walk-in fee or premature notification is issued.
    /// 2) When Booking recovers much later (+24h), <see cref="CheckoutSyncProcessor"/> calculates the final fee strictly from the original exit time, emits one notification, completes the reservation, and is idempotent if re-run.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckOut_WhenBookingUnavailable_DefersFeeAndReconcilesOnceOnRecoveryUsingOriginalExitTime()
    {
        var exitTime = new DateTimeOffset(2026, 11, 23, 10, 30, 0, TimeSpan.Zero);
        var clock = new MutableTimeProvider(exitTime);
        var resId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        // 2h30m stay => normal fee 40,000 VND; prepaid reservation paid 30,000 VND => 10,000 VND owed at 10:30 exit.
        var session = CreateSession(exitTime.UtcDateTime.AddMinutes(-150), reservationId: resId, ownerUserId: ownerId);

        CheckoutSyncTask? persistedTask = null;
        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var syncRepo = new Mock<ICheckoutSyncTaskRepository>();
        syncRepo.Setup(r => r.AddAsync(It.IsAny<CheckoutSyncTask>(), It.IsAny<CancellationToken>()))
            .Callback<CheckoutSyncTask, CancellationToken>((t, _) => persistedTask = t)
            .Returns(Task.CompletedTask);
        syncRepo.Setup(r => r.GetDueTasksAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => persistedTask != null && persistedTask.CompletedAtUtc == null ? [persistedTask] : []);

        var uow = new Mock<IUnitOfWork>();
        var images = new Mock<ISessionImageStorage>();
        var parking = new Mock<IParkingLotGrpcGateway>();
        parking.Setup(p => p.ReleaseSlotForPlateAsync(session.SlotId, session.SlotCode, session.ParkingLotId, session.Id, session.EntryLicensePlate, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleaseSlotResult(true, "OK"));
        var notifications = new Mock<INotificationSender>();
        var bookingLookup = new Mock<IPrepaidBookingLookup>();

        // Booking unavailable at check-out
        bookingLookup.Setup(b => b.LookupByReservationIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(PrepaidLookupStatus.ServiceUnavailable));

        var handler = new ConfirmCheckOutCommandHandler(
            sessionRepo.Object, uow.Object, images.Object, parking.Object,
            notifications.Object, NullLogger<ConfirmCheckOutCommandHandler>.Instance, clock,
            bookingLookup.Object, syncRepo.Object);

        var dto = await handler.Handle(MakeCheckOutCmd(session), CancellationToken.None);

        dto.FeePendingReconciliation.Should().BeTrue();
        dto.TotalFeeVnd.Should().Be(0);
        dto.ExitTimeUtc.Should().Be(exitTime.UtcDateTime);
        dto.SlotReleased.Should().BeTrue();
        persistedTask.Should().NotBeNull();
        persistedTask!.NeedsFeeReconciliation.Should().BeTrue();
        persistedTask.FeeReconciled.Should().BeFalse();
        persistedTask.SlotReleased.Should().BeTrue();
        persistedTask.CompletedAtUtc.Should().BeNull();
        notifications.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);

        // Advance clock by 24 hours; Booking recovers and returns the 30,000 VND reservation.
        clock.SetUtcNow(exitTime.AddHours(24));
        bookingLookup.Setup(b => b.LookupByReservationIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(
                PrepaidLookupStatus.Found,
                new PrepaidBookingInfo(resId, "RSV-100", 30_000, BookingType: "Hourly",
                    StartTimeUtc: exitTime.UtcDateTime.AddHours(-3), EndTimeUtc: exitTime.UtcDateTime.AddMinutes(-30))));
        bookingLookup.Setup(b => b.CompleteReservationWithOutcomeAsync(resId, session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingCompletionResult(true));

        var processor = new CheckoutSyncProcessor(
            syncRepo.Object, sessionRepo.Object, parking.Object, uow.Object,
            notifications.Object, NullLogger<CheckoutSyncProcessor>.Instance, bookingLookup.Object, clock);

        var firstSweep = await processor.ProcessDueTasksAsync(25, CancellationToken.None);
        var secondSweep = await processor.ProcessDueTasksAsync(25, CancellationToken.None);

        firstSweep.Should().Be(1);
        secondSweep.Should().Be(0);
        session.FeePendingReconciliation.Should().BeFalse();
        session.TotalFeeVnd.Should().Be(10_000); // Computed from 2h30m original stay (40k - 30k), NOT 26h30m!
        session.ExitTimeUtc.Should().Be(exitTime.UtcDateTime);
        session.BookingCompleted.Should().BeTrue();
        persistedTask.IsFullySynced.Should().BeTrue();
        persistedTask.CompletedAtUtc.Should().NotBeNull();
        notifications.Verify(n => n.SendAsync(It.Is<NotificationMessage>(m => m.UserId == ownerId && m.DedupKey == $"session:{session.Id}:checkout"), It.IsAny<CancellationToken>()), Times.Once);
        bookingLookup.Verify(b => b.CompleteReservationWithOutcomeAsync(resId, session.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that when Parking refuses or times out at check-out, <see cref="ParkingSession.SlotReleased"/>
    /// remains false until <see cref="CheckoutSyncProcessor"/> retries and succeeds after Parking recovers.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckOut_WhenParkingUnavailable_MarksSlotNotReleasedAndRetriesViaOutbox()
    {
        var exitTime = new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);
        var clock = new MutableTimeProvider(exitTime);
        var session = CreateSession(exitTime.UtcDateTime.AddMinutes(-45));

        CheckoutSyncTask? persistedTask = null;
        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var syncRepo = new Mock<ICheckoutSyncTaskRepository>();
        syncRepo.Setup(r => r.AddAsync(It.IsAny<CheckoutSyncTask>(), It.IsAny<CancellationToken>()))
            .Callback<CheckoutSyncTask, CancellationToken>((t, _) => persistedTask = t)
            .Returns(Task.CompletedTask);
        syncRepo.Setup(r => r.GetDueTasksAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => persistedTask != null && persistedTask.CompletedAtUtc == null && persistedTask.NextRetryAtUtc <= clock.GetUtcNow().UtcDateTime
                ? [persistedTask]
                : []);

        var uow = new Mock<IUnitOfWork>();
        var images = new Mock<ISessionImageStorage>();
        var parking = new Mock<IParkingLotGrpcGateway>();
        parking.SetupSequence(p => p.ReleaseSlotForPlateAsync(session.SlotId, session.SlotCode, session.ParkingLotId, session.Id, session.EntryLicensePlate, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleaseSlotResult(false, "Parking unavailable"))
            .ReturnsAsync(new ReleaseSlotResult(true, "Released"));
        var notifications = new Mock<INotificationSender>();

        var handler = new ConfirmCheckOutCommandHandler(
            sessionRepo.Object, uow.Object, images.Object, parking.Object,
            notifications.Object, NullLogger<ConfirmCheckOutCommandHandler>.Instance, clock,
            null, syncRepo.Object);

        var dto = await handler.Handle(MakeCheckOutCmd(session), CancellationToken.None);

        dto.SlotReleased.Should().BeFalse();
        session.SlotReleased.Should().BeFalse();
        persistedTask.Should().NotBeNull();
        persistedTask!.SlotReleased.Should().BeFalse();
        persistedTask.CompletedAtUtc.Should().BeNull();

        clock.SetUtcNow(exitTime.AddSeconds(20));
        var processor = new CheckoutSyncProcessor(
            syncRepo.Object, sessionRepo.Object, parking.Object, uow.Object,
            notifications.Object, NullLogger<CheckoutSyncProcessor>.Instance, null, clock);

        var synced = await processor.ProcessDueTasksAsync(25, CancellationToken.None);

        synced.Should().Be(1);
        session.SlotReleased.Should().BeTrue();
        persistedTask.IsFullySynced.Should().BeTrue();
        persistedTask.CompletedAtUtc.Should().NotBeNull();
    }

    /// <summary>
    /// Verifies that <see cref="PrepaidBookingGrpcLookup"/> accurately distinguishes found bookings,
    /// confirmed missing/unpaid bookings, and gRPC transport failures across lookup and completion methods.
    /// </summary>
    [Fact]
    public async Task PrepaidBookingGrpcLookup_DistinguishesFoundNotFoundAndServiceUnavailable()
    {
        var resId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var client = new Mock<BookingGrpc.BookingGrpcClient>();

        client.SetupSequence(c => c.GetBookingByIdAsync(It.IsAny<GetBookingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new GetBookingResponse
            {
                Exists = true,
                ReservationId = subId.ToString(),
                ReservationCode = "SUB-99",
                Status = "Active",
                TotalAmount = 1_500_000,
                OrderKind = "MonthlySubscription",
                BookingType = "Monthly"
            }))
            .Returns(Call(new GetBookingResponse { Exists = true, ReservationId = resId.ToString(), Status = "Cancelled", TotalAmount = 30_000 }))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "timeout")));

        client.SetupSequence(c => c.CompleteReservationAsync(It.IsAny<CompleteReservationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new CompleteReservationResponse { Success = true, Message = "Done" }))
            .Returns(Call(new CompleteReservationResponse { Success = false, Message = "Invalid state" }))
            .Throws(new RpcException(new Status(StatusCode.DeadlineExceeded, "timeout")));

        var lookup = new PrepaidBookingGrpcLookup(client.Object, NullLogger<PrepaidBookingGrpcLookup>.Instance);

        var monthlyFound = await lookup.LookupByReservationIdAsync(subId);
        monthlyFound!.Status.Should().Be(PrepaidLookupStatus.Found);
        monthlyFound.Booking!.IsMonthly.Should().BeTrue();

        var cancelled = await lookup.LookupByReservationIdAsync(resId);
        cancelled!.Status.Should().Be(PrepaidLookupStatus.NotFound);

        var unavailable = await lookup.LookupByReservationIdAsync(resId);
        unavailable!.Status.Should().Be(PrepaidLookupStatus.ServiceUnavailable);

        (await lookup.CompleteReservationWithOutcomeAsync(resId, Guid.NewGuid()))!.Success.Should().BeTrue();

        var refused = await lookup.CompleteReservationWithOutcomeAsync(resId, Guid.NewGuid());
        refused!.Success.Should().BeFalse();
        refused.IsTransientFailure.Should().BeFalse();

        var transientFail = await lookup.CompleteReservationWithOutcomeAsync(resId, Guid.NewGuid());
        transientFail!.Success.Should().BeFalse();
        transientFail.IsTransientFailure.Should().BeTrue();
    }
}
