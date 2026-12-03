using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationQuote;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetSlotSchedules;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Tests.Application;

public class AdditionalQueriesAndCommandsTests
{
    private readonly Mock<IReservationRepository> _repoMock = new();
    private readonly Mock<IParkingSlotGateway> _slotGatewayMock = new();
    private readonly Mock<IPaymentStatusClient> _paymentClientMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();
    private readonly Mock<INotificationSender> _notificationSenderMock = new();
    private readonly Mock<ILogger<ExpirePendingReservationsHandler>> _expireLoggerMock = new();

    private static Reservation MakeReservation(Guid slotId, string slotCode, ReservationStatus status)
    {
        var r = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotId, slotCode,
            Guid.NewGuid(), "51A-12345", "Car4To7",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3),
            totalAmount: 50_000, holdDurationMinutes: 15,
            parkingLotName: "Lot A");

        if (status == ReservationStatus.Confirmed) r.MarkAsConfirmed();
        if (status == ReservationStatus.Cancelled) r.MarkAsCancelled();
        if (status == ReservationStatus.Expired) r.MarkAsExpired();

        return r;
    }

    [Fact]
    public void GetSlotAvailabilityQueryValidator_ShouldValidateCorrectly()
    {
        var validator = new GetSlotAvailabilityQueryValidator();

        var valid = new GetSlotAvailabilityQuery(Guid.NewGuid(), DateTime.UtcNow, DateTime.UtcNow.AddHours(2), 1);
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidLot = new GetSlotAvailabilityQuery(Guid.Empty, DateTime.UtcNow, DateTime.UtcNow.AddHours(2));
        validator.TestValidate(invalidLot).ShouldHaveValidationErrorFor(x => x.ParkingLotId);

        var invalidTime = new GetSlotAvailabilityQuery(Guid.NewGuid(), DateTime.UtcNow.AddHours(2), DateTime.UtcNow);
        validator.TestValidate(invalidTime).ShouldHaveValidationErrorFor(x => x.EndTime);
    }

    [Fact]
    public void GetReservationQuoteQueryValidator_ShouldValidateCorrectly()
    {
        var validator = new GetReservationQuoteQueryValidator();

        var valid = new GetReservationQuoteQuery(Guid.NewGuid(), DateTime.UtcNow, DateTime.UtcNow.AddHours(2), "Hourly");
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidLot = new GetReservationQuoteQuery(Guid.Empty, DateTime.UtcNow, DateTime.UtcNow.AddHours(2));
        validator.TestValidate(invalidLot).ShouldHaveValidationErrorFor(x => x.ParkingLotId);

        var invalidTime = new GetReservationQuoteQuery(Guid.NewGuid(), DateTime.UtcNow.AddHours(2), DateTime.UtcNow);
        validator.TestValidate(invalidTime).ShouldHaveValidationErrorFor(x => x.EndTime);
    }

    /// <summary>Excludes occupied slots from a future window until Parking reports checkout.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetSlotAvailabilityQueryHandler_ShouldFilterBusyInactiveAndOccupiedSlotsUntilCheckout()
    {
        var lotId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(1);
        var end = DateTime.UtcNow.AddHours(3);
        var busySlotId = Guid.NewGuid();
        var availableSlotId = Guid.NewGuid();
        var occupiedSlotId = Guid.NewGuid();
        var maintenanceSlotId = Guid.NewGuid();
        var inactiveSlotId = Guid.NewGuid();

        var allSlots = new List<BookableSlotInfo>
        {
            new(availableSlotId, "A-01", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "Car4To7", "Available", lotId, "Central Lot", true, true, ""),
            new(occupiedSlotId, "A-05", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "Car4To7", "Occupied", lotId, "Central Lot", true, false, ""),
            new(busySlotId, "A-02", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "Car4To7", "Available", lotId, "Central Lot", true, true, ""),
            new(maintenanceSlotId, "A-03", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "Car4To7", "Maintenance", lotId, "Central Lot", true, false, ""),
            new(inactiveSlotId, "A-04", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "Car4To7", "Available", lotId, "Central Lot", false, false, "")
        };

        _slotGatewayMock.Setup(g => g.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
                        .ReturnsAsync(allSlots);
        _repoMock.Setup(r => r.GetBusySlotIdsAsync(lotId, start, end, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new HashSet<Guid> { busySlotId });

        var handler = new GetSlotAvailabilityQueryHandler(_slotGatewayMock.Object, _repoMock.Object);
        var query = new GetSlotAvailabilityQuery(lotId, start, end);
        var result = await handler.Handle(query, CancellationToken.None);

        result.Select(s => s.Id).Should().Equal(availableSlotId);

        allSlots[1] = allSlots[1] with { CurrentStatus = "Available", IsBookable = true };
        var afterCheckout = await handler.Handle(query, CancellationToken.None);

        afterCheckout.Select(s => s.Id).Should().Equal(availableSlotId, occupiedSlotId);
    }

    [Fact]
    public async Task GetSlotAvailabilityQueryHandler_ShouldFilterByFloorNumber_IncludingGroundFloorZero()
    {
        var lotId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(2);
        var end = DateTime.UtcNow.AddHours(4);
        var groundSlotId = Guid.NewGuid();
        var floor1SlotId = Guid.NewGuid();

        var allSlots = new List<BookableSlotInfo>
        {
            new(groundSlotId, "G-A01", Guid.NewGuid(), 0, Guid.NewGuid(), "Zone A", "Car", "Available", lotId, "Central Lot", true, true, ""),
            new(floor1SlotId, "1-A01", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "Car", "Available", lotId, "Central Lot", true, true, "")
        };

        _slotGatewayMock.Setup(g => g.GetSlotsOfLotAsync(lotId, 0, It.IsAny<CancellationToken>()))
                        .ReturnsAsync(allSlots);
        _repoMock.Setup(r => r.GetBusySlotIdsAsync(lotId, start, end, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new HashSet<Guid>());

        var handler = new GetSlotAvailabilityQueryHandler(_slotGatewayMock.Object, _repoMock.Object);
        var result = await handler.Handle(new GetSlotAvailabilityQuery(lotId, start, end, FloorNumber: 0), CancellationToken.None);

        result.Should().ContainSingle(s => s.Id == groundSlotId && s.FloorNumber == 0);
    }

    [Fact]
    public void GetSlotSchedulesQueryValidator_ShouldValidateCorrectly()
    {
        var validator = new GetSlotSchedulesQueryValidator();

        var valid = new GetSlotSchedulesQuery(Guid.NewGuid(), DateTime.UtcNow, DateTime.UtcNow.AddDays(1), "A-01");
        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();

        var invalidLot = new GetSlotSchedulesQuery(Guid.Empty, DateTime.UtcNow, DateTime.UtcNow.AddHours(2));
        validator.TestValidate(invalidLot).ShouldHaveValidationErrorFor(x => x.ParkingLotId);

        var invalidRange = new GetSlotSchedulesQuery(Guid.NewGuid(), DateTime.UtcNow.AddHours(2), DateTime.UtcNow);
        validator.TestValidate(invalidRange).ShouldHaveValidationErrorFor(x => x.To);

        var tooLongSpan = new GetSlotSchedulesQuery(Guid.NewGuid(), DateTime.UtcNow, DateTime.UtcNow.AddDays(32));
        validator.TestValidate(tooLongSpan).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task GetSlotSchedulesQueryHandler_ShouldProjectBookedIntervals()
    {
        var lotId = Guid.NewGuid();
        var from = new DateTime(2026, 11, 16, 0, 0, 0, DateTimeKind.Utc);
        var to = from.AddDays(1);

        _repoMock.Setup(r => r.GetActiveIntervalsByLotAsync(lotId, from, to, "G-A01", It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new List<(string SlotCode, DateTime StartTime, DateTime EndTime)>
                 {
                     ("G-A01", from.AddHours(8), from.AddHours(10)),
                     ("G-A01", from.AddHours(13), from.AddHours(15))
                 });

        var handler = new GetSlotSchedulesQueryHandler(_repoMock.Object);
        var result = await handler.Handle(new GetSlotSchedulesQuery(lotId, from, to, "G-A01"), CancellationToken.None);

        result.Should().HaveCount(2);
        result[0].SlotCode.Should().Be("G-A01");
        result[0].StartTime.Should().Be(from.AddHours(8));
        result[1].EndTime.Should().Be(from.AddHours(15));
    }

    [Fact]
    public async Task GetMyReservationsQueryHandler_ShouldReturnPagedReservations()
    {
        var userId = Guid.NewGuid();
        var r1 = MakeReservation(Guid.NewGuid(), "A-01", ReservationStatus.Pending);
        var r2 = MakeReservation(Guid.NewGuid(), "A-02", ReservationStatus.Confirmed);

        _repoMock.Setup(r => r.GetHistoryPagedByUserAsync(userId, null, null, 1, 50, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync((new List<Reservation> { r1, r2 }, 2));

        var handler = new GetMyReservationsQueryHandler(_repoMock.Object);
        var result = await handler.Handle(new GetMyReservationsQuery(userId, 0, 100), CancellationToken.None);

        result.Items.Should().HaveCount(2);
        result.TotalCount.Should().Be(2);
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(50); // Capped at 50
        result.Items[0].CreatedAt.Should().Be(r1.CreatedAt);
    }

    [Fact]
    public async Task GetMyReservationsQueryHandler_ShouldNormalizeLifecycleStatusAndRejectInvalidStatus()
    {
        var userId = Guid.NewGuid();
        _repoMock.Setup(r => r.GetHistoryPagedByUserAsync(userId, "active", "Lot A", 2, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync((new List<Reservation>(), 0));

        var handler = new GetMyReservationsQueryHandler(_repoMock.Object);
        await handler.Handle(new GetMyReservationsQuery(userId, 2, 10, "  ACTIVE ", "Lot A"), CancellationToken.None);

        _repoMock.Verify(
            r => r.GetHistoryPagedByUserAsync(userId, "active", "Lot A", 2, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Once);

        var act = () => handler.Handle(new GetMyReservationsQuery(userId, 1, 10, "invalid_status", null), CancellationToken.None);
        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Theory]
    [InlineData("payment_pending")]
    [InlineData("parking_pending")]
    public async Task GetMyReservationsQueryHandler_ShouldAcceptCanonicalHistoryStatusAliases(string alias)
    {
        var userId = Guid.NewGuid();
        _repoMock.Setup(r => r.GetHistoryPagedByUserAsync(userId, alias, null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync((new List<Reservation>(), 0));

        var handler = new GetMyReservationsQueryHandler(_repoMock.Object);
        await handler.Handle(new GetMyReservationsQuery(userId, 1, 10, alias, null), CancellationToken.None);

        _repoMock.Verify(
            r => r.GetHistoryPagedByUserAsync(userId, alias, null, 1, 10, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void ReservationDtoFromEntity_ShouldResolveCanonicalLifecycleStatuses()
    {
        var now = DateTime.UtcNow;

        var livePending = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            Guid.NewGuid(), "51A-11111", "car4", now.AddHours(2), now.AddHours(4), 50_000, holdDurationMinutes: 15);
        var lapsedPending = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-02",
            Guid.NewGuid(), "51A-22222", "car4", now.AddHours(2), now.AddHours(4), 50_000, holdDurationMinutes: -5);
        var confirmedFuture = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-03",
            Guid.NewGuid(), "51A-33333", "car4", now.AddHours(1), now.AddHours(3), 50_000);
        confirmedFuture.MarkAsConfirmed();

        var activeNow = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-04",
            Guid.NewGuid(), "51A-44444", "car4", now.AddHours(-1), now.AddHours(1), 50_000);
        activeNow.MarkAsConfirmed();

        var expiredAfterEnd = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-05",
            Guid.NewGuid(), "51A-55555", "car4", now.AddHours(-4), now.AddHours(-1), 50_000);
        expiredAfterEnd.MarkAsConfirmed();

        var completedStay = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-06",
            Guid.NewGuid(), "51A-66666", "car4", now.AddHours(-5), now.AddHours(-3), 50_000);
        completedStay.MarkAsConfirmed();
        completedStay.MarkAsCompleted();

        var unpaidExpired = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-07",
            Guid.NewGuid(), "51A-77777", "car4", now.AddHours(2), now.AddHours(4), 50_000);
        unpaidExpired.MarkAsExpired();

        var cancelled = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-08",
            Guid.NewGuid(), "51A-88888", "car4", now.AddHours(2), now.AddHours(4), 50_000);
        cancelled.MarkAsCancelled(100);

        ReservationDto.FromEntity(livePending, now).Status.Should().Be("Pending");
        ReservationDto.FromEntity(confirmedFuture, now).Status.Should().Be("Confirmed");
        ReservationDto.FromEntity(activeNow, now, isCheckedIn: false).Status.Should().Be("Confirmed");
        ReservationDto.FromEntity(activeNow, now, isCheckedIn: true).Status.Should().Be("Active");
        ReservationDto.FromEntity(expiredAfterEnd, now).Status.Should().Be("Expired");
        ReservationDto.FromEntity(completedStay, now).Status.Should().Be("Expired");
        ReservationDto.FromEntity(cancelled, now).Status.Should().Be("Cancelled");
        ReservationDto.FromEntity(unpaidExpired, now).Status.Should().Be("Cancelled");
        ReservationDto.FromEntity(lapsedPending, now).Status.Should().Be("Cancelled");
    }

    [Fact]
    public async Task GetMyReservationsSummaryQueryHandler_ShouldMapSummaryDto()
    {
        var userId = Guid.NewGuid();
        _repoMock.Setup(r => r.GetHistorySummaryByUserAsync(userId, "EV", It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new ReservationHistorySummary(12, 1, 3, 2, 4, 2));

        var handler = new GetMyReservationsSummaryQueryHandler(_repoMock.Object);
        var summary = await handler.Handle(new GetMyReservationsSummaryQuery(userId, "EV"), CancellationToken.None);

        summary.Total.Should().Be(12);
        summary.PendingPayment.Should().Be(1);
        summary.Confirmed.Should().Be(3);
        summary.Active.Should().Be(2);
        summary.Expired.Should().Be(4);
        summary.Cancelled.Should().Be(2);
    }

    [Fact]
    public async Task HasActiveBookingByPlateHandler_ShouldCallRepository()
    {
        _repoMock.Setup(r => r.HasActiveReservationForPlateAsync("51F-12345", It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync(true);

        var handler = new HasActiveBookingByPlateHandler(_repoMock.Object);
        var result = await handler.Handle(new HasActiveBookingByPlateQuery("51F-12345"), CancellationToken.None);

        result.Should().BeTrue();
    }

    [Fact]
    public async Task CheckActiveBookingForCheckInHandler_ShouldReturnDto_OrNull()
    {
        var lotId = Guid.NewGuid();
        var r = MakeReservation(Guid.NewGuid(), "A-01", ReservationStatus.Confirmed);

        _repoMock.Setup(r => r.GetActiveConfirmedForPlateAsync("51F-12345", lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync(r);

        var handler = new CheckActiveBookingForCheckInHandler(_repoMock.Object);
        var found = await handler.Handle(new CheckActiveBookingForCheckInQuery("51F-12345", lotId), CancellationToken.None);

        found.Should().NotBeNull();
        found!.SlotCode.Should().Be("A-01");

        _repoMock.Setup(r => r.GetActiveConfirmedForPlateAsync("51F-00000", lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync((Reservation?)null);

        var notFound = await handler.Handle(new CheckActiveBookingForCheckInQuery("51F-00000", lotId), CancellationToken.None);
        notFound.Should().BeNull();
    }

    [Fact]
    public async Task ExpirePendingReservationsHandler_WhenEmpty_ShouldReturnZero()
    {
        _repoMock.Setup(r => r.GetExpiredPendingReservationsAsync(It.IsAny<DateTime>(), 50, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new List<Reservation>());

        var handler = new ExpirePendingReservationsHandler(
            _repoMock.Object, _slotGatewayMock.Object, _paymentClientMock.Object,
            _uowMock.Object, _notificationSenderMock.Object, _expireLoggerMock.Object);

        var count = await handler.Handle(new ExpirePendingReservationsCommand(), CancellationToken.None);
        count.Should().Be(0);
    }

    [Fact]
    public async Task ExpirePendingReservationsHandler_WhenUnpaid_ShouldExpireAndReleaseSlot()
    {
        var slotId = Guid.NewGuid();
        var r = MakeReservation(slotId, "A-01", ReservationStatus.Pending);

        _repoMock.Setup(r => r.GetExpiredPendingReservationsAsync(It.IsAny<DateTime>(), 50, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new List<Reservation> { r });
        _paymentClientMock.Setup(p => p.GetLatestForReservationAsync(r.Id, It.IsAny<CancellationToken>()))
                          .ReturnsAsync(new PaymentStatusInfo("Pending", 0, null));

        var handler = new ExpirePendingReservationsHandler(
            _repoMock.Object, _slotGatewayMock.Object, _paymentClientMock.Object,
            _uowMock.Object, _notificationSenderMock.Object, _expireLoggerMock.Object);

        var count = await handler.Handle(new ExpirePendingReservationsCommand(), CancellationToken.None);

        count.Should().Be(1);
        r.Status.Should().Be(ReservationStatus.Expired);
        _slotGatewayMock.Verify(g => g.ReleaseSlotHoldAsync(slotId, r.Id, It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _notificationSenderMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExpirePendingReservationsHandler_WhenPaidLateAndSlotRebooked_ShouldExpireAndRequestOneRefund()
    {
        // Arrange
        var slotId = Guid.NewGuid();
        var r = MakeReservation(slotId, "A-01", ReservationStatus.Pending);
        _repoMock.Setup(x => x.GetExpiredPendingReservationsAsync(It.IsAny<DateTime>(), 50, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new List<Reservation> { r });
        _paymentClientMock.Setup(p => p.GetLatestForReservationAsync(r.Id, It.IsAny<CancellationToken>()))
                          .ReturnsAsync(new PaymentStatusInfo("Completed", r.TotalAmount, DateTime.UtcNow));
        _repoMock.Setup(x => x.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync(true);
        var events = new Mock<IBookingEventPublisher>();
        var handler = new ExpirePendingReservationsHandler(
            _repoMock.Object, _slotGatewayMock.Object, _paymentClientMock.Object,
            _uowMock.Object, _notificationSenderMock.Object, _expireLoggerMock.Object, events.Object);

        // Act
        await handler.Handle(new ExpirePendingReservationsCommand(), CancellationToken.None);

        // Assert
        r.Status.Should().Be(ReservationStatus.Expired);
        events.Verify(e => e.RequestRefundAsync(r.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExpirePendingReservationsHandler_WhenPaidLateAndNotOverlapping_ShouldConfirm()
    {
        var slotId = Guid.NewGuid();
        var r = MakeReservation(slotId, "A-01", ReservationStatus.Pending);

        _repoMock.Setup(r => r.GetExpiredPendingReservationsAsync(It.IsAny<DateTime>(), 50, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new List<Reservation> { r });
        _paymentClientMock.Setup(p => p.GetLatestForReservationAsync(r.Id, It.IsAny<CancellationToken>()))
                          .ReturnsAsync(new PaymentStatusInfo("Completed", r.TotalAmount, DateTime.UtcNow));
        _repoMock.Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync(false);

        var handler = new ExpirePendingReservationsHandler(
            _repoMock.Object, _slotGatewayMock.Object, _paymentClientMock.Object,
            _uowMock.Object, _notificationSenderMock.Object, _expireLoggerMock.Object);

        var count = await handler.Handle(new ExpirePendingReservationsCommand(), CancellationToken.None);

        count.Should().Be(1);
        r.Status.Should().Be(ReservationStatus.Confirmed);
        // Starts in 1 hour: the Parking hold is placed shortly before start by HoldUpcomingReservations (B-01).
        _slotGatewayMock.Verify(g => g.HoldSlotAsync(slotId, r.Id, r.EndTime, r.UserId, r.PlateNumber, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExpirePendingReservationsHandler_WhenPaymentDown_ShouldRespectGracePeriod()
    {
        var slotId = Guid.NewGuid();
        var rWithinGrace = MakeReservation(slotId, "A-01", ReservationStatus.Pending);

        _repoMock.Setup(r => r.GetExpiredPendingReservationsAsync(It.IsAny<DateTime>(), 50, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(new List<Reservation> { rWithinGrace });
        _paymentClientMock.Setup(p => p.GetLatestForReservationAsync(rWithinGrace.Id, It.IsAny<CancellationToken>()))
                          .ThrowsAsync(new ServiceUnavailableException("Payment service down"));

        var handler = new ExpirePendingReservationsHandler(
            _repoMock.Object, _slotGatewayMock.Object, _paymentClientMock.Object,
            _uowMock.Object, _notificationSenderMock.Object, _expireLoggerMock.Object);

        var count = await handler.Handle(new ExpirePendingReservationsCommand(), CancellationToken.None);

        count.Should().Be(1);
        rWithinGrace.Status.Should().Be(ReservationStatus.Pending); // Still in grace period
    }
}
