using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// A reservation's price (peak surcharge included) is locked when it is booked, so the car taking its booked slot is
/// checked in at x1.0 even inside a peak window of the weekly schedule; a walk-in in the same window still pays peak.
/// </summary>
public class OccupyBookedSlotInPeakWindowTests
{
    private readonly Mock<IParkingLotRepository> _lots = new();
    private readonly Mock<IParkingSlotRepository> _slots = new();
    private readonly Mock<ILotPricingRepository> _pricing = new();
    private readonly Mock<ISender> _sender = new();
    private readonly ParkingLotGrpcService _service;
    private readonly ParkingLot _lot = ParkingLot.Create("LOT-BK", "Bãi đặt chỗ", "1 Đường A", 20);

    /// <summary>
    /// Wires the gRPC service to the real prepare handler; the lot's schedule has a x1.3 window containing now.
    /// </summary>
    public OccupyBookedSlotInPeakWindowTests()
    {
        var prepHandler = new PrepareOccupySlotHandler(
            _lots.Object, _slots.Object, _pricing.Object, new Mock<ILogger<PrepareOccupySlotHandler>>().Object);
        _sender.Setup(s => s.Send(It.IsAny<PrepareOccupySlotQuery>(), It.IsAny<CancellationToken>()))
            .Returns((PrepareOccupySlotQuery q, CancellationToken ct) => prepHandler.Handle(q, ct));
        _service = new ParkingLotGrpcService(_sender.Object, new Mock<ILogger<ParkingLotGrpcService>>().Object);
        _lots.Setup(r => r.GetByIdAsync(_lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_lot);

        var nowVn = TimeOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var terms = PricingTerms.Default with
        {
            MaxDynamicMultiplier = 1.5m,
            PeakWindows = [new PeakWindow(nowVn.AddMinutes(-30), nowVn.AddMinutes(30), PeakDays.All, 1.3m)]
        };
        _pricing.Setup(r => r.GetEffectiveAsync(_lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(LotPricingPolicy.Create(_lot.Id, 2, DateTime.UtcNow.AddDays(-1), null, terms));
        _slots.Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts> { [_lot.Id] = new(20, 18, Reserved: 0, Occupied: 2, Maintenance: 0) });

        var slot = ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied);
        _sender.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSlotDto.From(slot));
    }

    /// <summary>
    /// Checks a car into slot A01 through the rpc.
    /// </summary>
    /// <returns>The rpc response.</returns>
    private Task<OccupySlotResponse> OccupyAsync() => _service.OccupySlot(
        new OccupySlotRequest { ParkingLotId = _lot.Id.ToString(), SessionId = Guid.NewGuid().ToString(), LicensePlate = "51H-123.45", SlotCode = "A01" },
        new TestServerCallContext());

    /// <summary>Slot booked by a user, inside the peak window: x1.0 with no dynamic reason.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task BookedSlot_InsidePeakWindow_IsCheckedInAtStandardPrice()
    {
        var booked = ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false);
        booked.MarkAsReserved(Guid.NewGuid(), "51H-123.45", DateTime.UtcNow.AddMinutes(10));
        _slots.Setup(r => r.GetByCodeInLotAsync(_lot.Id, "A01", It.IsAny<CancellationToken>())).ReturnsAsync(booked);

        var response = await OccupyAsync();

        Assert.True(response.Success);
        Assert.Equal(1.0, response.DynamicMultiplier);
        Assert.Equal(nameof(DynamicPricingReason.None), response.DynamicPricingReason);
    }

    /// <summary>Control: the same window and an unbooked slot gives the walk-in the peak multiplier.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task WalkIn_InsideSamePeakWindow_PaysPeakMultiplier()
    {
        var free = ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false);
        _slots.Setup(r => r.GetByCodeInLotAsync(_lot.Id, "A01", It.IsAny<CancellationToken>())).ReturnsAsync(free);

        var response = await OccupyAsync();

        Assert.True(response.Success);
        Assert.Equal(1.3, response.DynamicMultiplier, 3);
        Assert.Equal(nameof(DynamicPricingReason.PeakHour), response.DynamicPricingReason);
    }
}
