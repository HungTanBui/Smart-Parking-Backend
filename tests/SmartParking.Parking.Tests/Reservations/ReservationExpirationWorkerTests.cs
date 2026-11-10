using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Parking.API.BackgroundServices;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Unit tests for ReservationExpirationWorker background service.
/// </summary>
public class ReservationExpirationWorkerTests
{
    private readonly Mock<IServiceScopeFactory> _scopeFactoryMock = new();
    private readonly Mock<IServiceScope> _scopeMock = new();
    private readonly Mock<IServiceProvider> _serviceProviderMock = new();
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IHubContext<ParkingHub, IParkingHubClient>> _hubContextMock = new();
    private readonly Mock<IHubClients<IParkingHubClient>> _hubClientsMock = new();
    private readonly Mock<IParkingHubClient> _clientProxyMock = new();
    private readonly Mock<ILogger<ReservationExpirationWorker>> _loggerMock = new();
    private readonly Mock<IPaymentStatusClient> _paymentsMock = new(); // default: no payment found
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly ReservationExpirationWorker _worker;

    public ReservationExpirationWorkerTests()
    {
        _scopeFactoryMock.Setup(s => s.CreateScope()).Returns(_scopeMock.Object);
        _scopeMock.Setup(s => s.ServiceProvider).Returns(_serviceProviderMock.Object);

        _serviceProviderMock.Setup(sp => sp.GetService(typeof(IReservationRepository))).Returns(_reservationRepoMock.Object);
        _serviceProviderMock.Setup(sp => sp.GetService(typeof(IParkingSlotRepository))).Returns(_slotRepoMock.Object);
        _serviceProviderMock.Setup(sp => sp.GetService(typeof(IUnitOfWork))).Returns(_unitOfWorkMock.Object);
        _serviceProviderMock.Setup(sp => sp.GetService(typeof(IHubContext<ParkingHub, IParkingHubClient>))).Returns(_hubContextMock.Object);
        _serviceProviderMock.Setup(sp => sp.GetService(typeof(IPaymentStatusClient))).Returns(_paymentsMock.Object);
        _serviceProviderMock.Setup(sp => sp.GetService(typeof(INotificationSender))).Returns(_notificationsMock.Object);

        _hubContextMock.Setup(h => h.Clients).Returns(_hubClientsMock.Object);
        _hubClientsMock.Setup(c => c.Group(It.IsAny<string>())).Returns(_clientProxyMock.Object);
        _hubClientsMock.Setup(c => c.All).Returns(_clientProxyMock.Object);

        _worker = new ReservationExpirationWorker(_scopeFactoryMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_WhenNoExpiredReservations_ShouldReturnZero()
    {
        // Arrange
        _reservationRepoMock
            .Setup(r => r.GetExpiredPendingReservationsAsync(It.IsAny<DateTime>(), 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Reservation>());

        // Act
        var count = await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        // Assert
        count.Should().Be(0);
        _reservationRepoMock.Verify(r => r.Update(It.IsAny<Reservation>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_WhenExpiredReservationsExist_ShouldExpireReservationReleaseSlotAndBroadcastSignalR()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        var reservation = Reservation.CreatePending(
            lotId, floorId, zoneId, slotId, "E-01",
            userId, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(-2), DateTime.UtcNow.AddHours(-1), 30_000);

        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "E-01", 1, 0, 0, 0, 0);
        slot.MarkAsReserved(userId, "51A-12345", reservation.HoldExpiresAt);

        _reservationRepoMock
            .Setup(r => r.GetExpiredPendingReservationsAsync(It.IsAny<DateTime>(), 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Reservation> { reservation });

        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        // Act
        var count = await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        // Assert
        count.Should().Be(1);
        reservation.Status.Should().Be(ReservationStatus.Expired);
        slot.Status.Should().Be(SlotStatus.Available);
        slot.ReservedByUserId.Should().BeNull();

        _reservationRepoMock.Verify(r => r.Update(reservation), Times.Once);
        _slotRepoMock.Verify(s => s.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _clientProxyMock.Verify(c => c.SlotStatusChanged(It.IsAny<ParkingSlotDto>()), Times.Exactly(2)); // Floor group + All
        _notificationsMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.DedupKey == $"reservation:{reservation.Id}:expired" && m.UserId == userId && !m.Body.Contains("51A") && m.LinkUrl == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_WhenSaveFails_ShouldNotNotify()
    {
        // Arrange
        ExpiredHoldOnReservedSlot();
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("db down"));

        // Act
        var act = () => _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        _notificationsMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private (Reservation Reservation, ParkingSlot Slot) ExpiredHoldOnReservedSlot(int holdMinutes = -1)
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "E-02", 2, 0, 0, 0, 0);
        var reservation = Reservation.CreatePending(
            lotId, floorId, zoneId, slot.Id, "E-02", userId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(10), DateTime.UtcNow.AddHours(2), 30_000, holdDurationMinutes: holdMinutes);
        slot.MarkAsReserved(userId, "51A-12345", reservation.HoldExpiresAt);

        _reservationRepoMock
            .Setup(r => r.GetExpiredPendingReservationsAsync(It.IsAny<DateTime>(), 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Reservation> { reservation });
        _slotRepoMock.Setup(s => s.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        return (reservation, slot);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_WhenPaidInFullJustAfterTheHold_ConfirmsInsteadOfExpiring()
    {
        var (reservation, slot) = ExpiredHoldOnReservedSlot();
        _paymentsMock
            .Setup(p => p.GetLatestForReservationAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 30_000, DateTime.UtcNow));

        await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        reservation.Status.Should().Be(ReservationStatus.Confirmed);
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedUntil.Should().Be(reservation.EndTime);
        _notificationsMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.DedupKey == $"reservation:{reservation.Id}:confirmed"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_WhenPaidLessThanTheTotal_StillExpires()
    {
        var (reservation, _) = ExpiredHoldOnReservedSlot();
        _paymentsMock
            .Setup(p => p.GetLatestForReservationAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 1_000, DateTime.UtcNow));

        await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        reservation.Status.Should().Be(ReservationStatus.Expired);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_WhenPaymentServiceIsDown_LeavesItPendingForTheNextTick()
    {
        var (reservation, slot) = ExpiredHoldOnReservedSlot();
        _paymentsMock
            .Setup(p => p.GetLatestForReservationAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("down"));

        await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        reservation.Status.Should().Be(ReservationStatus.Pending);
        slot.Status.Should().Be(SlotStatus.Reserved);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_WhenPaymentStaysDownPastTheGrace_ExpiresAndFreesTheSlot()
    {
        var (reservation, slot) = ExpiredHoldOnReservedSlot(holdMinutes: -(ReservationExpirationWorker.PaymentOutageGraceMinutes + 1));
        _paymentsMock
            .Setup(p => p.GetLatestForReservationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("down"));

        await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        reservation.Status.Should().Be(ReservationStatus.Expired);
        slot.Status.Should().Be(SlotStatus.Available);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_WhenPaymentIsDown_AsksItOnlyOncePerBatch()
    {
        var (first, _) = ExpiredHoldOnReservedSlot();
        var second = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "E-03", Guid.NewGuid(), "51A-54321", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000, holdDurationMinutes: -1);
        _reservationRepoMock
            .Setup(r => r.GetExpiredPendingReservationsAsync(It.IsAny<DateTime>(), 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Reservation> { first, second });
        _paymentsMock
            .Setup(p => p.GetLatestForReservationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("down"));

        await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        _paymentsMock.Verify(p => p.GetLatestForReservationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
        second.Status.Should().Be(ReservationStatus.Pending);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_PaidLate_ButSlotNowBookedBySomeoneElse_ExpiresForRefund()
    {
        var (reservation, _) = ExpiredHoldOnReservedSlot();
        _paymentsMock
            .Setup(p => p.GetLatestForReservationAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 30_000, DateTime.UtcNow));
        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(reservation.SlotId, reservation.StartTime, reservation.EndTime, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        reservation.Status.Should().Be(ReservationStatus.Expired);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_DoesNotFreeASlotTheUserHoldsForAnotherBooking()
    {
        var (reservation, slot) = ExpiredHoldOnReservedSlot();
        // Same user, same slot, but held by their current confirmed booking until it ends.
        slot.MarkAsReserved(reservation.UserId, "51A-12345", DateTime.UtcNow.AddHours(3));

        await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        reservation.Status.Should().Be(ReservationStatus.Expired);
        slot.Status.Should().Be(SlotStatus.Reserved);
    }
}

