using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.LookupReservations;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetStaffReservations;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Tests.BugRepro;

namespace SmartParking.Booking.Tests.Application;

public class LookupAndCancelPaidTests
{
    private readonly Mock<IReservationRepository> _repo = new();
    private readonly Mock<IParkingSlotGateway> _parking = new();
    private readonly Mock<IBookingEventPublisher> _events = new();
    private readonly Guid _lotId = Guid.NewGuid();
    private readonly Guid _staffId = Guid.NewGuid();

    private LookupReservationsQueryHandler Lookup() => new(_repo.Object, new LotAccess(_parking.Object));
    private LotCaller Staff => new(_staffId, false, false, true);

    /// <summary>Verifies that the roster reads only the requested lot after verifying duty.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task StaffRoster_RequiresDutyAndUsesLotScopedPagination()
    {
        var query = new GetStaffReservationsQuery(_lotId, Staff, 2, 15, "51A");
        var handler = new GetStaffReservationsQueryHandler(_repo.Object, new LotAccess(_parking.Object));
        _parking.Setup(p => p.IsStaffOnDutyAsync(_staffId, _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var denied = () => handler.Handle(query, CancellationToken.None);
        await denied.Should().ThrowAsync<ForbiddenException>();
        _repo.VerifyNoOtherCalls();

        _parking.Setup(p => p.IsStaffOnDutyAsync(_staffId, _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var reservation = ReservationFactory.Confirmed(Guid.NewGuid(), DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), lotId: _lotId);
        _repo.Setup(r => r.GetPagedByLotAsync(_lotId, "51A", 2, 15, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<Reservation> { reservation }, 16));
        var result = await handler.Handle(query, CancellationToken.None);

        result.Items.Should().ContainSingle(item => item.Id == reservation.Id);
        result.TotalPages.Should().Be(2);
    }

    [Fact]
    public async Task Lookup_WhenStaffNotOnDutyAtLot_ShouldThrowForbidden()
    {
        // Arrange
        _parking.Setup(p => p.IsStaffOnDutyAsync(_staffId, _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        var act = () => Lookup().Handle(new LookupReservationsQuery(_lotId, "RES-1", null, Staff), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Lookup_WhenCodeBelongsToAnotherLot_ShouldReturnNothing()
    {
        // Arrange
        _parking.Setup(p => p.IsStaffOnDutyAsync(_staffId, _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var other = ReservationFactory.Confirmed(Guid.NewGuid(), DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2));
        _repo.Setup(r => r.GetByCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(other);

        // Act
        var result = await Lookup().Handle(new LookupReservationsQuery(_lotId, "res-1", null, Staff), CancellationToken.None);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Lookup_WhenPlateGiven_ShouldReturnLiveReservationsOfThatLot()
    {
        // Arrange
        _parking.Setup(p => p.IsStaffOnDutyAsync(_staffId, _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var r = ReservationFactory.Confirmed(Guid.NewGuid(), DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), lotId: _lotId);
        _repo.Setup(x => x.GetLiveForPlateAtLotAsync("51A12345", _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(new List<Reservation> { r });

        // Act
        var result = await Lookup().Handle(new LookupReservationsQuery(_lotId, null, "51A12345", Staff), CancellationToken.None);

        // Assert
        result.Should().ContainSingle(d => d.Id == r.Id);
    }

    [Fact]
    public async Task Lookup_WhenNoCodeOrPlate_ShouldThrowBadRequest()
    {
        // Act
        var act = () => Lookup().Handle(new LookupReservationsQuery(_lotId, " ", null, Staff), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task Cancel_WhenManagerCancelsPaidBookingInsideLastHour_ShouldStillRefundInFull()
    {
        // Arrange
        var driver = Guid.NewGuid();
        var manager = Guid.NewGuid();
        var r = ReservationFactory.Confirmed(driver, DateTime.UtcNow.AddMinutes(20), DateTime.UtcNow.AddHours(2), lotId: _lotId);
        _repo.Setup(x => x.GetByIdAsync(r.Id, It.IsAny<CancellationToken>())).ReturnsAsync(r);
        _parking.Setup(p => p.GetLotManagerIdAsync(_lotId, It.IsAny<CancellationToken>())).ReturnsAsync(manager);
        var handler = new CancelReservationCommandHandler(_repo.Object, _parking.Object, Mock.Of<IUnitOfWork>(),
            Mock.Of<INotificationSender>(), new LotAccess(_parking.Object), _events.Object);

        // Act
        await handler.Handle(new CancelReservationCommand(r.Id, new LotCaller(manager, false, true, false)), CancellationToken.None);

        // Assert
        r.Status.Should().Be(ReservationStatus.Cancelled);
        _events.Verify(e => e.RequestRefundAsync(r.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Cancel_WhenPaidBookingAlreadyStarted_ShouldRefuse()
    {
        // Arrange
        var driver = Guid.NewGuid();
        var r = ReservationFactory.Confirmed(driver, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddHours(2), lotId: _lotId);
        _repo.Setup(x => x.GetByIdAsync(r.Id, It.IsAny<CancellationToken>())).ReturnsAsync(r);
        var handler = new CancelReservationCommandHandler(_repo.Object, _parking.Object, Mock.Of<IUnitOfWork>(),
            Mock.Of<INotificationSender>(), new LotAccess(_parking.Object), _events.Object);

        // Act
        var act = () => handler.Handle(new CancelReservationCommand(r.Id, new LotCaller(driver, false, false, false)), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BusinessRuleException>();
        r.Status.Should().Be(ReservationStatus.Confirmed);
    }
}
