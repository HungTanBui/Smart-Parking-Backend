using System.Reflection;
using FluentAssertions;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SmartParking.Booking.API.Controllers;
using SmartParking.Booking.Application;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Booking took over /api/v1/reservations from Parking; these pin the round-1 Parking fixes (C3, H14, validation) here too.
/// </summary>
public class BookingSecurityRegressionTests
{
    private readonly Mock<IReservationRepository> _repo = new();
    private readonly Mock<IParkingSlotGateway> _parking = new();
    private readonly Guid _lotId = Guid.NewGuid();
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly Reservation _reservation;

    public BookingSecurityRegressionTests()
    {
        _reservation = Reservation.CreatePending(
            _lotId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            _ownerId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);
        _repo.Setup(r => r.GetByIdAsync(_reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_reservation);
    }

    private Task<SmartParking.Booking.Application.DTOs.ReservationDto> Get(LotCaller caller) =>
        new GetReservationByIdQueryHandler(_repo.Object, new LotAccess(_parking.Object))
            .Handle(new GetReservationByIdQuery(_reservation.Id, caller), CancellationToken.None);

    private Task<SmartParking.Booking.Application.DTOs.ReservationDto> Cancel(LotCaller caller) =>
        new CancelReservationCommandHandler(_repo.Object, _parking.Object, Mock.Of<IUnitOfWork>(), Mock.Of<INotificationSender>(), new LotAccess(_parking.Object), Mock.Of<IBookingEventPublisher>())
            .Handle(new CancelReservationCommand(_reservation.Id, caller), CancellationToken.None);

    [Fact]
    public void Controller_HasNoRestConfirmRoute_SoCustomersCannotConfirmWithoutPaying()
    {
        var templates = typeof(ReservationsController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>())
            .Select(a => a.Template)
            .ToList();

        templates.Should().NotContain("{id:guid}/confirm");
        templates.Should().Contain("{id:guid}/confirm-payment");
    }

    [Fact]
    public async Task Get_StaffNotOnDutyAtLot_Returns404()
    {
        var staff = Guid.NewGuid();
        _parking.Setup(p => p.IsStaffOnDutyAsync(staff, _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await FluentActions.Awaiting(() => Get(new LotCaller(staff, false, false, true))).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Get_StaffOnDutyAtLot_ReturnsReservation()
    {
        var staff = Guid.NewGuid();
        _parking.Setup(p => p.IsStaffOnDutyAsync(staff, _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        (await Get(new LotCaller(staff, false, false, true))).Id.Should().Be(_reservation.Id);
    }

    [Fact]
    public async Task Get_ManagerOfAnotherLot_Returns404()
    {
        _parking.Setup(p => p.GetLotManagerIdAsync(_lotId, It.IsAny<CancellationToken>())).ReturnsAsync(Guid.NewGuid());

        await FluentActions.Awaiting(() => Get(new LotCaller(Guid.NewGuid(), false, true, false))).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Get_ManagerOfLot_ReturnsReservation()
    {
        var manager = Guid.NewGuid();
        _parking.Setup(p => p.GetLotManagerIdAsync(_lotId, It.IsAny<CancellationToken>())).ReturnsAsync(manager);

        (await Get(new LotCaller(manager, false, true, false))).Id.Should().Be(_reservation.Id);
    }

    [Fact]
    public async Task Get_Admin_ReturnsReservationWithoutAskingParking()
    {
        (await Get(new LotCaller(Guid.NewGuid(), true, false, false))).Id.Should().Be(_reservation.Id);
        _parking.Verify(p => p.GetLotManagerIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Cancel_StaffOnDutyAtLot_Returns404_StaffIsReadOnly()
    {
        var staff = Guid.NewGuid();
        _parking.Setup(p => p.IsStaffOnDutyAsync(staff, _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await FluentActions.Awaiting(() => Cancel(new LotCaller(staff, false, false, true))).Should().ThrowAsync<NotFoundException>();
        _parking.Verify(p => p.ReleaseSlotHoldAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Cancel_ManagerOfAnotherLot_Returns404()
    {
        _parking.Setup(p => p.GetLotManagerIdAsync(_lotId, It.IsAny<CancellationToken>())).ReturnsAsync(Guid.NewGuid());

        await FluentActions.Awaiting(() => Cancel(new LotCaller(Guid.NewGuid(), false, true, false))).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Cancel_ManagerOfLot_Cancels()
    {
        var manager = Guid.NewGuid();
        _parking.Setup(p => p.GetLotManagerIdAsync(_lotId, It.IsAny<CancellationToken>())).ReturnsAsync(manager);

        (await Cancel(new LotCaller(manager, false, true, false))).Status.Should().Be("Cancelled");
    }

    [Fact]
    public async Task Cancel_Admin_Cancels()
    {
        (await Cancel(new LotCaller(Guid.NewGuid(), true, false, false))).Status.Should().Be("Cancelled");
    }

    [Fact]
    public async Task MediatorPipeline_RunsValidators_BeforeTheHandler()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddBookingApplication();
        services.AddSingleton(_repo.Object);
        services.AddSingleton(_parking.Object);
        services.AddSingleton(Mock.Of<IUnitOfWork>());
        services.AddSingleton(Mock.Of<INotificationSender>());
        services.AddSingleton<SmartParking.Booking.Application.Interfaces.IVehicleOwnershipClient>(new OwnsEveryPlate());
        using var provider = services.BuildServiceProvider();

        var invalid = new CreatePendingReservationCommand(
            UserId: Guid.NewGuid(),
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51A-99999",
            VehicleType: "car4",
            StartTime: DateTime.UtcNow.AddHours(2),
            EndTime: DateTime.UtcNow.AddHours(1));

        await FluentActions.Awaiting(() => provider.GetRequiredService<ISender>().Send(invalid))
            .Should().ThrowAsync<ValidationException>();
        _repo.Verify(r => r.HasActivePendingReservationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
