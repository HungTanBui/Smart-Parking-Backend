using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationExtensionPayment;
using SmartParking.Booking.Application.Features.Reservations.Commands.ExtendReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationExtensionQuote;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Unit tests for hourly reservation extension quotes, commands, payment confirmation, and gRPC projections.
/// </summary>
public class ExtendReservationTests
{
    private static readonly DateTime BaseStartUtc = new(2026, 12, 10, 3, 0, 0, DateTimeKind.Utc); // 10:00 VN
    private static readonly DateTime BaseEndUtc = new(2026, 12, 10, 5, 0, 0, DateTimeKind.Utc);   // 12:00 VN
    private static readonly DateTime NowBeforeEndUtc = new(2026, 12, 10, 4, 30, 0, DateTimeKind.Utc);

    private readonly Mock<IReservationRepository> _reservationRepo = new();
    private readonly Mock<IReservationExtensionRepository> _extensionRepo = new();
    private readonly Mock<IParkingSlotGateway> _parkingGateway = new();
    private readonly Mock<ISessionActivityClient> _sessionClient = new();
    private readonly Mock<INotificationSender> _notifications = new();
    private readonly Mock<IPaymentStatusClient> _paymentClient = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    public ExtendReservationTests()
    {
        _parkingGateway
            .Setup(g => g.GetLotPricingAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        _extensionRepo
            .Setup(r => r.HasAwaitingPaymentAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _extensionRepo
            .Setup(r => r.GetAwaitingPaymentAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ReservationExtension>());

        _reservationRepo
            .Setup(r => r.HasOverlappingReservationAsync(
                It.IsAny<Guid>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<Guid?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
    }

    [Fact]
    public async Task Extend_PayAtExit_MovesEndTimeCallsSessionAndNotifiesOwner()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var newEndUtc = BaseEndUtc.AddHours(1); // 06:00 UTC = 13:00 VN (10/12)
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);

        ReservationExtension? savedExtension = null;
        _extensionRepo
            .Setup(r => r.AddAsync(It.IsAny<ReservationExtension>(), It.IsAny<CancellationToken>()))
            .Callback<ReservationExtension, CancellationToken>((ext, _) => savedExtension = ext)
            .Returns(Task.CompletedTask);

        NotificationMessage? sentNotification = null;
        _notifications
            .Setup(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((msg, _) => sentNotification = msg)
            .Returns(Task.CompletedTask);

        var handler = CreateExtendHandler(NowBeforeEndUtc);

        var result = await handler.Handle(
            new ExtendReservationCommand(reservation.Id, reservation.UserId, newEndUtc, PayNow: false),
            CancellationToken.None);

        reservation.EndTime.Should().Be(newEndUtc);
        result.Status.Should().Be("PayAtExit");
        result.PayNow.Should().BeFalse();
        result.OldEndTime.Should().Be(BaseEndUtc);
        result.NewEndTime.Should().Be(newEndUtc);
        result.AmountVnd.Should().Be(10_000L);
        savedExtension.Should().NotBeNull();

        _sessionClient.Verify(
            s => s.UpdateBookedEndTimeAsync(reservation.Id, newEndUtc, It.IsAny<CancellationToken>()),
            Times.Once);

        sentNotification.Should().NotBeNull();
        sentNotification!.UserId.Should().Be(reservation.UserId);
        sentNotification.DedupKey.Should().Be($"booking:{reservation.Id}:extend:{result.Id}");
        sentNotification.Body.Should().Be("Gia hạn đặt chỗ thành công – ô A-01 tới 13:00 10/12 (giờ VN)");
    }

    [Fact]
    public async Task Extend_PayNow_CreatesAwaitingPaymentAndMovesEndTime()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var newEndUtc = BaseEndUtc.AddHours(1);
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);

        var handler = CreateExtendHandler(NowBeforeEndUtc);

        var result = await handler.Handle(
            new ExtendReservationCommand(reservation.Id, reservation.UserId, newEndUtc, PayNow: true),
            CancellationToken.None);

        reservation.EndTime.Should().Be(newEndUtc);
        result.Status.Should().Be("AwaitingPayment");
        result.PayNow.Should().BeTrue();
        _sessionClient.Verify(
            s => s.UpdateBookedEndTimeAsync(reservation.Id, newEndUtc, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Extend_SessionFailureIsBestEffort_DoesNotFailCommand()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var newEndUtc = BaseEndUtc.AddHours(1);
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        _sessionClient
            .Setup(s => s.UpdateBookedEndTimeAsync(reservation.Id, newEndUtc, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Session unreachable"));

        var handler = CreateExtendHandler(NowBeforeEndUtc);

        var result = await handler.Handle(
            new ExtendReservationCommand(reservation.Id, reservation.UserId, newEndUtc, PayNow: false),
            CancellationToken.None);

        result.Status.Should().Be("PayAtExit");
        reservation.EndTime.Should().Be(newEndUtc);
    }

    [Fact]
    public async Task Extend_AfterEndTime_IsRejected()
    {
        var reservation = CreateConfirmedHourlyReservation();
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);

        var handler = CreateExtendHandler(BaseEndUtc); // now == EndTime

        var act = () => handler.Handle(
            new ExtendReservationCommand(reservation.Id, reservation.UserId, BaseEndUtc.AddHours(1), PayNow: false),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.Message.Should().Be(ErrorCodes.MSG_EXTENSION_RESERVATION_ENDED);
    }

    [Fact]
    public async Task Extend_OverlappingSlot_IsRejected()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var newEndUtc = BaseEndUtc.AddHours(1);
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        _reservationRepo
            .Setup(r => r.HasOverlappingReservationAsync(
                reservation.SlotId,
                BaseEndUtc,
                newEndUtc,
                reservation.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var handler = CreateExtendHandler(NowBeforeEndUtc);

        var act = () => handler.Handle(
            new ExtendReservationCommand(reservation.Id, reservation.UserId, newEndUtc, PayNow: false),
            CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Extend_ExceedingSevenDays_IsRejected()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var tooFarEndUtc = BaseStartUtc.AddDays(7).AddMinutes(15);
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);

        var handler = CreateExtendHandler(NowBeforeEndUtc);

        var act = () => handler.Handle(
            new ExtendReservationCommand(reservation.Id, reservation.UserId, tooFarEndUtc, PayNow: false),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_EXTENSION_MAX_DURATION_EXCEEDED);
    }

    [Fact]
    public async Task Extend_NotOwner_ThrowsNotFound()
    {
        var reservation = CreateConfirmedHourlyReservation();
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);

        var handler = CreateExtendHandler(NowBeforeEndUtc);

        var act = () => handler.Handle(
            new ExtendReservationCommand(reservation.Id, Guid.NewGuid(), BaseEndUtc.AddHours(1), PayNow: false),
            CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Extend_AbandonedAwaitingPayment_IsSwitchedToPayAtExit_AndNewExtensionProceeds()
    {
        var reservation = CreateConfirmedHourlyReservation();
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        var abandoned = ReservationExtension.Create(
            reservation.Id, reservation.UserId, BaseEndUtc.AddMinutes(-30), BaseEndUtc, 10_000L, payNow: true, nowUtc: NowBeforeEndUtc);
        _extensionRepo
            .Setup(r => r.GetAwaitingPaymentAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([abandoned]);

        var handler = CreateExtendHandler(NowBeforeEndUtc);

        var result = await handler.Handle(
            new ExtendReservationCommand(reservation.Id, reservation.UserId, BaseEndUtc.AddHours(1), PayNow: false),
            CancellationToken.None);

        _extensionRepo.Verify(r => r.TrySwitchToPayAtExitAsync(abandoned.Id, It.IsAny<CancellationToken>()), Times.Once);
        result.Status.Should().Be("PayAtExit");
    }

    [Fact]
    public async Task Quote_ReturnsFeeDifference_AndChecksAvailability()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var newEndUtc = BaseEndUtc.AddHours(1);
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);

        var expectedOld = ReservationFeeCalculator.CalculateDetailed(BaseStartUtc, BaseEndUtc, PricingTerms.Default).Total;
        var expectedNew = ReservationFeeCalculator.CalculateDetailed(BaseStartUtc, newEndUtc, PricingTerms.Default).Total;

        var handler = new GetReservationExtensionQuoteQueryHandler(
            _reservationRepo.Object,
            _extensionRepo.Object,
            _parkingGateway.Object,
            subscriptionRepository: null,
            timeProvider: new FixedTimeProvider(NowBeforeEndUtc));

        var quote = await handler.Handle(
            new GetReservationExtensionQuoteQuery(reservation.Id, reservation.UserId, newEndUtc),
            CancellationToken.None);

        quote.Available.Should().BeTrue();
        quote.Reason.Should().BeNull();
        quote.ExtraMinutes.Should().Be(60);
        quote.AmountVnd.Should().Be(expectedNew - expectedOld);
    }

    [Fact]
    public async Task ConfirmPayment_WhenPaid_MarksExtensionPaidIdempotently()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var extension = ReservationExtension.Create(
            reservation.Id,
            reservation.UserId,
            BaseEndUtc,
            BaseEndUtc.AddHours(1),
            amountVnd: 10_000L,
            payNow: true,
            nowUtc: NowBeforeEndUtc);
        var paymentTxId = Guid.NewGuid();

        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        _extensionRepo.Setup(r => r.GetByIdAsync(extension.Id, It.IsAny<CancellationToken>())).ReturnsAsync(extension);
        _paymentClient
            .Setup(p => p.GetPaymentEvidenceAsync(extension.Id, "BookingExtension", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 10_000L, NowBeforeEndUtc, paymentTxId, "BookingExtension"));

        var handler = new ConfirmReservationExtensionPaymentCommandHandler(
            _reservationRepo.Object,
            _extensionRepo.Object,
            _paymentClient.Object,
            _unitOfWork.Object,
            new FixedTimeProvider(NowBeforeEndUtc));

        var first = await handler.Handle(
            new ConfirmReservationExtensionPaymentCommand(reservation.Id, extension.Id, reservation.UserId),
            CancellationToken.None);

        first.Status.Should().Be("Paid");
        extension.PaymentTransactionId.Should().Be(paymentTxId);

        var second = await handler.Handle(
            new ConfirmReservationExtensionPaymentCommand(reservation.Id, extension.Id, reservation.UserId),
            CancellationToken.None);

        second.Status.Should().Be("Paid");
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConfirmPayment_WhenWrongAmount_ThrowsBusinessRuleException()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var extension = ReservationExtension.Create(
            reservation.Id,
            reservation.UserId,
            BaseEndUtc,
            BaseEndUtc.AddHours(1),
            amountVnd: 10_000L,
            payNow: true,
            nowUtc: NowBeforeEndUtc);

        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        _extensionRepo.Setup(r => r.GetByIdAsync(extension.Id, It.IsAny<CancellationToken>())).ReturnsAsync(extension);
        _paymentClient
            .Setup(p => p.GetPaymentEvidenceAsync(extension.Id, "BookingExtension", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 5_000L, NowBeforeEndUtc, Guid.NewGuid(), "BookingExtension"));

        var handler = new ConfirmReservationExtensionPaymentCommandHandler(
            _reservationRepo.Object,
            _extensionRepo.Object,
            _paymentClient.Object,
            _unitOfWork.Object,
            new FixedTimeProvider(NowBeforeEndUtc));

        var act = () => handler.Handle(
            new ConfirmReservationExtensionPaymentCommand(reservation.Id, extension.Id, reservation.UserId),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_PAYMENT_AMOUNT_MISMATCH);
    }

    [Fact]
    public async Task GrpcQueries_IncludePaidExtensionAmountAndExtendedEndTime_AndReturnAwaitingExtensionOrder()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var extendedEnd = BaseEndUtc.AddHours(1);
        reservation.ExtendEndTime(extendedEnd);

        var awaitingExtension = ReservationExtension.Create(
            reservation.Id,
            reservation.UserId,
            extendedEnd,
            extendedEnd.AddHours(1),
            amountVnd: 10_000L,
            payNow: true,
            nowUtc: NowBeforeEndUtc);
        typeof(ReservationExtension)
            .GetProperty(nameof(ReservationExtension.Reservation))!
            .SetValue(awaitingExtension, reservation);

        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        _reservationRepo.Setup(r => r.GetActiveConfirmedForPlateAsync(reservation.PlateNumber, reservation.ParkingLotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);
        _extensionRepo.Setup(r => r.GetPaidAmountSumAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(10_000L);
        _extensionRepo.Setup(r => r.GetByIdWithReservationAsync(awaitingExtension.Id, It.IsAny<CancellationToken>())).ReturnsAsync(awaitingExtension);

        var getBookingHandler = new GetBookingForGrpcHandler(_reservationRepo.Object, null, _extensionRepo.Object);
        var bookingDto = await getBookingHandler.Handle(new GetBookingForGrpcQuery(reservation.Id), CancellationToken.None);

        bookingDto.Should().NotBeNull();
        bookingDto!.TotalAmount.Should().Be(50_000L);
        bookingDto.EndTime.Should().Be(extendedEnd);
        bookingDto.PaidEndTime.Should().BeNull();
        bookingDto.IsExtensionOrder.Should().BeFalse();

        var checkInHandler = new CheckActiveBookingForCheckInHandler(_reservationRepo.Object, null, _extensionRepo.Object);
        var checkInDto = await checkInHandler.Handle(
            new CheckActiveBookingForCheckInQuery(reservation.PlateNumber, reservation.ParkingLotId, NowBeforeEndUtc),
            CancellationToken.None);

        checkInDto.Should().NotBeNull();
        checkInDto!.TotalAmount.Should().Be(50_000L);
        checkInDto.EndTime.Should().Be(extendedEnd);

        var extOrderDto = await getBookingHandler.Handle(new GetBookingForGrpcQuery(awaitingExtension.Id), CancellationToken.None);
        extOrderDto.Should().NotBeNull();
        extOrderDto!.IsExtensionOrder.Should().BeTrue();
        extOrderDto.ExtensionAmount.Should().Be(10_000L);
        extOrderDto.Status.Should().Be("AwaitingPayment");
    }

    private ExtendReservationCommandHandler CreateExtendHandler(DateTime nowUtc) =>
        new(
            _reservationRepo.Object,
            _extensionRepo.Object,
            _parkingGateway.Object,
            _sessionClient.Object,
            _notifications.Object,
            _unitOfWork.Object,
            NullLogger<ExtendReservationCommandHandler>.Instance,
            subscriptionRepository: null,
            timeProvider: new FixedTimeProvider(nowUtc));

    private static Reservation CreateConfirmedHourlyReservation()
    {
        var reservation = Reservation.CreatePending(
            parkingLotId: Guid.NewGuid(),
            floorId: Guid.NewGuid(),
            zoneId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "A-01",
            userId: Guid.NewGuid(),
            plateNumber: "51A-12345",
            vehicleType: "car4",
            startTime: BaseStartUtc,
            endTime: BaseEndUtc,
            totalAmount: 40_000L,
            bookingType: BookingType.Hourly,
            originalAmount: 40_000L);
        reservation.MarkAsConfirmed(Guid.NewGuid());
        return reservation;
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }

    [Fact]
    public async Task GrpcLookups_UnpaidExtension_ReportPaidWindowEndBeforeExtendedEnd()
    {
        var reservation = CreateConfirmedHourlyReservation();
        reservation.ExtendEndTime(BaseEndUtc.AddHours(2));
        _reservationRepo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        _reservationRepo.Setup(r => r.GetActiveConfirmedForPlateAsync(reservation.PlateNumber, reservation.ParkingLotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);
        _extensionRepo.Setup(r => r.GetPaidWindowEndAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(BaseEndUtc);

        var bookingDto = await new GetBookingForGrpcHandler(_reservationRepo.Object, null, _extensionRepo.Object)
            .Handle(new GetBookingForGrpcQuery(reservation.Id), CancellationToken.None);
        var checkInDto = await new CheckActiveBookingForCheckInHandler(_reservationRepo.Object, null, _extensionRepo.Object)
            .Handle(new CheckActiveBookingForCheckInQuery(reservation.PlateNumber, reservation.ParkingLotId, NowBeforeEndUtc), CancellationToken.None);

        bookingDto!.EndTime.Should().Be(BaseEndUtc.AddHours(2));
        bookingDto.PaidEndTime.Should().Be(BaseEndUtc);
        checkInDto!.PaidEndTime.Should().Be(BaseEndUtc);
    }

    [Fact]
    public async Task GetBookingForGrpc_ReturnsAllExtensionIdsForReservation()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var extId1 = Guid.NewGuid();
        var extId2 = Guid.NewGuid();

        _reservationRepo
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);
        _extensionRepo
            .Setup(r => r.GetIdsByReservationAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([extId1, extId2]);

        var withExtensions = await new GetBookingForGrpcHandler(_reservationRepo.Object, null, _extensionRepo.Object)
            .Handle(new GetBookingForGrpcQuery(reservation.Id), CancellationToken.None);

        withExtensions.Should().NotBeNull();
        withExtensions!.ExtensionIds.Should().Equal(extId1, extId2);

        var withoutExtensionRepo = await new GetBookingForGrpcHandler(_reservationRepo.Object, null, null)
            .Handle(new GetBookingForGrpcQuery(reservation.Id), CancellationToken.None);

        withoutExtensionRepo.Should().NotBeNull();
        withoutExtensionRepo!.ExtensionIds.Should().BeNull();
    }

    [Fact]
    public async Task GrpcExtensionOrder_AfterReservationCompleted_IsNotPayable()
    {
        var reservation = CreateConfirmedHourlyReservation();
        var awaiting = ReservationExtension.Create(
            reservation.Id, reservation.UserId, BaseEndUtc, BaseEndUtc.AddHours(1), 10_000L, payNow: true, nowUtc: NowBeforeEndUtc);
        typeof(ReservationExtension)
            .GetProperty(nameof(ReservationExtension.Reservation))!
            .SetValue(awaiting, reservation);
        reservation.MarkAsCompleted();
        _extensionRepo.Setup(r => r.GetByIdWithReservationAsync(awaiting.Id, It.IsAny<CancellationToken>())).ReturnsAsync(awaiting);

        var dto = await new GetBookingForGrpcHandler(_reservationRepo.Object, null, _extensionRepo.Object)
            .Handle(new GetBookingForGrpcQuery(awaiting.Id), CancellationToken.None);

        dto.Should().BeNull();
    }
}
