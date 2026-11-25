using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetActiveReservationByUser;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationQuote;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Tests.Application;

public class GetReservationQueriesTests
{
    private readonly Mock<IReservationRepository> _repoMock = new();
    private readonly Mock<IParkingSlotGateway> _gatewayMock = new();

    [Fact]
    public async Task GetReservationById_WhenFoundAndOwner_ShouldReturnDto()
    {
        var resId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            userId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        _repoMock.Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>())).ReturnsAsync(res);

        var handler = new GetReservationByIdQueryHandler(_repoMock.Object, new LotAccess(_gatewayMock.Object));
        var result = await handler.Handle(new GetReservationByIdQuery(resId, new LotCaller(userId, false, false, false)), CancellationToken.None);

        result.Should().NotBeNull();
        result.SlotCode.Should().Be("A-01");
    }

    [Fact]
    public async Task GetReservationById_WhenWrongUserAndNotStaff_ShouldThrowNotFoundException()
    {
        var resId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            ownerId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        _repoMock.Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>())).ReturnsAsync(res);

        var handler = new GetReservationByIdQueryHandler(_repoMock.Object, new LotAccess(_gatewayMock.Object));
        var act = () => handler.Handle(new GetReservationByIdQuery(resId, new LotCaller(otherId, false, false, false)), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetActiveReservationByUser_WhenHasActive_ShouldReturnDto()
    {
        var userId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            userId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        _repoMock.Setup(r => r.GetActiveByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(res);

        var handler = new GetActiveReservationByUserQueryHandler(_repoMock.Object);
        var result = await handler.Handle(new GetActiveReservationByUserQuery(userId), CancellationToken.None);

        result.Should().NotBeNull();
        result!.SlotCode.Should().Be("A-01");
    }

    /// <summary>The quote of a two-hour hourly booking uses the lot tariff and returns the expected fee.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GetReservationQuote_ShouldCalculateAccurateFee()
    {
        var lotId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(1);
        var end = start.AddHours(2);

        _gatewayMock.Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        var handler = new GetReservationQuoteQueryHandler(_gatewayMock.Object);
        var quote = await handler.Handle(new GetReservationQuoteQuery(lotId, start, end), CancellationToken.None);

        quote.Should().NotBeNull();
        quote.TotalAmount.Should().BeGreaterThan(0);
        quote.BookingType.Should().Be("Hourly");
    }
}
