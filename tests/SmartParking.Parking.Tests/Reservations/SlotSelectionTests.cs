using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Task 23 (Module 4): slot availability for a time window, time-conflict check and auto-picking a slot.
/// </summary>
public class SlotSelectionTests
{
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<ILotPricingRepository> _pricingRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private readonly Guid _lotId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly DateTime _start = DateTime.UtcNow.AddMinutes(5); // starts soon, so the slot is taken now
    private readonly DateTime _end = DateTime.UtcNow.AddHours(3);

    private CreatePendingReservationCommandHandler CreateHandler() =>
        new(_reservationRepoMock.Object, _slotRepoMock.Object, _pricingRepoMock.Object, _unitOfWorkMock.Object,
            new Mock<SmartParking.Parking.Application.Interfaces.INotificationSender>().Object);

    private ParkingSlot NewSlot(string code) =>
        ParkingSlot.Create(_lotId, Guid.NewGuid(), Guid.NewGuid(), code, 1, 0, 0, 0, 0);

    private CreatePendingReservationCommand Command(Guid? slotId) =>
        new(_userId, _lotId, slotId, "51A-12345", "car4", _start, _end);

    private void LotHas(params ParkingSlot[] slots) =>
        _slotRepoMock.Setup(r => r.GetSlotsOfLotAsync(_lotId, null, It.IsAny<CancellationToken>())).ReturnsAsync(slots);

    private void Busy(params Guid[] slotIds) =>
        _reservationRepoMock
            .Setup(r => r.GetBusySlotIdsAsync(_lotId, _start, _end, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slotIds.ToHashSet());

    [Fact]
    public async Task Availability_ExcludesSlotsWithOverlappingReservationsAndNonAvailableSlots()
    {
        var free = NewSlot("A-02");
        var booked = NewSlot("A-01");
        var reservedNow = NewSlot("A-03");
        reservedNow.MarkAsReserved(Guid.NewGuid(), "30A-11111", DateTime.UtcNow.AddMinutes(10));
        LotHas(booked, free, reservedNow);
        Busy(booked.Id);

        var result = await new GetSlotAvailabilityQueryHandler(_slotRepoMock.Object, _reservationRepoMock.Object)
            .Handle(new GetSlotAvailabilityQuery(_lotId, _start, _end), CancellationToken.None);

        result.Select(s => s.SlotCode).Should().Equal("A-02");
    }

    [Fact]
    public async Task Create_WhenSlotHasOverlappingReservation_ThrowsTimeConflict()
    {
        var slot = NewSlot("A-01");
        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slot.Id, _start, _end, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => CreateHandler().Handle(Command(slot.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_TIME_CONFLICT);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_WithoutSlotId_PicksFirstFreeSlotByCode()
    {
        var a1 = NewSlot("A-01");
        var a2 = NewSlot("A-02");
        LotHas(a2, a1);
        Busy(a1.Id);
        _slotRepoMock.Setup(r => r.GetByIdAsync(a2.Id, It.IsAny<CancellationToken>())).ReturnsAsync(a2);

        var result = await CreateHandler().Handle(Command(null), CancellationToken.None);

        result.SlotCode.Should().Be("A-02");
        a2.Status.Should().Be(SlotStatus.Reserved);
    }

    [Fact]
    public async Task Create_WithoutSlotId_WhenLotIsFull_ThrowsNoSlotAvailable()
    {
        var a1 = NewSlot("A-01");
        LotHas(a1);
        Busy(a1.Id);

        var act = () => CreateHandler().Handle(Command(null), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_NO_SLOT_AVAILABLE);
    }

    [Fact]
    public void Validator_AllowsMissingSlotId_ButRejectsEmptyGuid()
    {
        var validator = new CreatePendingReservationCommandValidator();

        validator.Validate(Command(null)).IsValid.Should().BeTrue();
        validator.Validate(Command(Guid.Empty)).IsValid.Should().BeFalse();
    }
}
