using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// GAP-RESID: a session stores the booking it was opened under, and check-in/check-out use that link.
/// </summary>
public class ReservationLinkTests
{
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ISessionImageStorage> _images = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLot = new();
    private readonly Mock<IVehicleGrpcGateway> _vehicles = new();
    private readonly Mock<INotificationSender> _notifications = new();
    private readonly Mock<IPrepaidBookingLookup> _prepaid = new();
    private readonly Guid _lotId = Guid.NewGuid();

    private ConfirmCheckInCommandHandler CheckInHandler() =>
        new(_sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object, _vehicles.Object,
            _notifications.Object, NullLogger<ConfirmCheckInCommandHandler>.Instance, _prepaid.Object);

    private ConfirmCheckInCommand CheckIn() =>
        new(LicensePlate: "51K-882.99", AssignedSlot: "G-A01", Confidence: 96, AutoAccepted: true,
            FullImageBytes: null, FullImageContentType: null, CroppedPlateDataUrl: null, BodyType: null,
            ParkingLotId: _lotId, StaffUserId: Guid.NewGuid(), StaffName: "Staff");

    private ParkingSession? _saved;

    private void ArrangeCheckIn(PrepaidBookingInfo? booking, bool reservationTaken = false)
    {
        _sessions.Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);
        _sessions.Setup(r => r.ExistsByReservationIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservationTaken);
        _sessions.Setup(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()))
            .Callback<ParkingSession, CancellationToken>((s, _) => _saved = s)
            .Returns(Task.CompletedTask);
        _parkingLot.Setup(g => g.OccupySlotAsync(_lotId, "G-A01", It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "Occupied", Guid.NewGuid(), "G-A01", _lotId, SessionPricingSnapshot.Default));
        _prepaid.Setup(p => p.FindAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(booking);
    }

    [Fact]
    public async Task CheckIn_WithActiveBooking_LinksReservationId()
    {
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RSV-1", 30_000);
        ArrangeCheckIn(booking);

        var dto = await CheckInHandler().Handle(CheckIn(), CancellationToken.None);

        _saved!.ReservationId.Should().Be(booking.ReservationId);
        dto.ReservationId.Should().Be(booking.ReservationId);
    }

    [Fact]
    public async Task CheckIn_WithoutBooking_LeavesReservationIdNull()
    {
        ArrangeCheckIn(null);

        var dto = await CheckInHandler().Handle(CheckIn(), CancellationToken.None);

        _saved!.ReservationId.Should().BeNull();
        dto.ReservationId.Should().BeNull();
    }

    [Fact]
    public async Task CheckIn_WhenReservationAlreadyUsed_StillChecksInWithoutLink()
    {
        ArrangeCheckIn(new PrepaidBookingInfo(Guid.NewGuid(), "RSV-2", 30_000), reservationTaken: true);

        var act = () => CheckInHandler().Handle(CheckIn(), CancellationToken.None);

        await act.Should().NotThrowAsync();
        _saved!.ReservationId.Should().BeNull();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CheckOut_CompletesTheStoredReservation()
    {
        var reservationId = Guid.NewGuid();
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(), parkingLotId: _lotId, slotId: Guid.NewGuid(), slotCode: "A01",
            entryLicensePlate: "51H-611.01", entryFullImagePath: "p", entryCroppedPlatePath: "p",
            entryConfidence: 95, entryAutoAccepted: true, pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-60), reservationId: reservationId);
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _prepaid.Setup(p => p.FindAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(reservationId, "RSV-3", 30_000));
        var handler = new ConfirmCheckOutCommandHandler(
            _sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object, _notifications.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance, FixedTimeProvider.Daytime, _prepaid.Object);

        await handler.Handle(
            new ConfirmCheckOutCommand(
                SessionId: session.Id, EntryLicensePlate: "51H-611.01", ExitLicensePlate: "51H-611.01",
                AssignedSlot: "A01", Confidence: 95, TotalFeeVnd: null, FullImageBytes: null,
                FullImageContentType: null, CroppedPlateDataUrl: null, ParkingLotId: _lotId,
                CallerRole: "Staff", FeeOverrideReason: null),
            CancellationToken.None);

        _prepaid.Verify(p => p.CompleteReservationAsync(reservationId, session.Id, It.IsAny<CancellationToken>()), Times.Once);
    }
}
