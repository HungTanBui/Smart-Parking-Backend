using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Commands.ReleaseExpiredSlotHolds;

/// <summary>
/// Releases slots stuck in <see cref="SlotStatus.Reserved"/> after their hold expiration
/// (<see cref="ParkingSlot.ReservedUntil"/>) has elapsed (e.g., no-show paid bookings past end time).
/// </summary>
/// <param name="AsOfUtc">Optional UTC timestamp override for deterministic evaluation in tests.</param>
public sealed record ReleaseExpiredSlotHoldsCommand(DateTime? AsOfUtc = null) : IRequest<int>;

/// <summary>
/// Handles <see cref="ReleaseExpiredSlotHoldsCommand"/> by transitioning expired held slots back to
/// <see cref="SlotStatus.Available"/> (or their armed Safety Switch <see cref="ParkingSlot.PendingStatus"/>),
/// recording audit history, and broadcasting updates over SignalR.
/// </summary>
public sealed class ReleaseExpiredSlotHoldsCommandHandler : IRequestHandler<ReleaseExpiredSlotHoldsCommand, int>
{
    private const int BatchLimit = 100;

    private readonly IParkingSlotRepository _slotRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILotStatusChangedNotifier? _notifier;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReleaseExpiredSlotHoldsCommandHandler>? _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="ReleaseExpiredSlotHoldsCommandHandler"/>.
    /// </summary>
    /// <param name="slotRepository">Repository for querying and updating parking slots.</param>
    /// <param name="unitOfWork">Unit of work for committing database changes.</param>
    /// <param name="notifier">Optional SignalR notifier for broadcasting released slot updates.</param>
    /// <param name="timeProvider">Optional time provider; defaults to <see cref="TimeProvider.System"/>.</param>
    /// <param name="logger">Optional logger.</param>
    public ReleaseExpiredSlotHoldsCommandHandler(
        IParkingSlotRepository slotRepository,
        IUnitOfWork unitOfWork,
        ILotStatusChangedNotifier? notifier = null,
        TimeProvider? timeProvider = null,
        ILogger<ReleaseExpiredSlotHoldsCommandHandler>? logger = null)
    {
        _slotRepository = slotRepository;
        _unitOfWork = unitOfWork;
        _notifier = notifier;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger;
    }

    /// <summary>
    /// Finds expired reserved slots, resets their hold state (honoring armed Safety Switch transitions),
    /// persists changes, and notifies SignalR subscribers.
    /// </summary>
    /// <param name="request">The release command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of expired slot holds released.</returns>
    public async Task<int> Handle(ReleaseExpiredSlotHoldsCommand request, CancellationToken cancellationToken)
    {
        var nowUtc = request.AsOfUtc ?? _timeProvider.GetUtcNow().UtcDateTime;
        var expiredSlots = await _slotRepository.GetExpiredReservedSlotsAsync(nowUtc, BatchLimit, cancellationToken);
        if (expiredSlots.Count == 0)
        {
            return 0;
        }

        var releasedSlots = new List<ParkingSlot>(expiredSlots.Count);

        foreach (var slot in expiredSlots)
        {
            if (slot.Status != SlotStatus.Reserved ||
                !slot.ReservedUntil.HasValue ||
                slot.ReservedUntil.Value > nowUtc)
            {
                continue;
            }

            var targetStatus = slot.PendingStatus ?? SlotStatus.Available;
            var sqlReleased = await _slotRepository.TryReleaseExpiredHoldSqlAsync(
                slot.Id,
                slot.ReservedByReservationId,
                slot.ReservedUntil.Value,
                nowUtc,
                targetStatus,
                cancellationToken);

            if (sqlReleased == false)
            {
                continue;
            }

            SlotStatusHistory history;
            if (slot.PendingStatus.HasValue)
            {
                // Honor Safety Switch (OR-LOT-05) if maintenance/unavailable was queued while held.
                slot.UpdateStatus(targetStatus, null, null, null, null);
                history = SlotStatusHistory.Create(
                    slot.Id,
                    SlotStatus.Reserved,
                    targetStatus,
                    $"SafetySwitch auto-transition to {targetStatus} after reservation hold expired",
                    "System/HoldExpiration",
                    null);
            }
            else
            {
                slot.MarkAsAvailable();
                history = SlotStatusHistory.Create(
                    slot.Id,
                    SlotStatus.Reserved,
                    SlotStatus.Available,
                    "Reservation hold expired",
                    "System/HoldExpiration",
                    null);
            }

            await _slotRepository.AddStatusHistoryAsync(history, cancellationToken);
            if (sqlReleased == null)
            {
                slot.StatusHistories.Add(history);
                await _slotRepository.UpdateAsync(slot, cancellationToken);
            }

            releasedSlots.Add(slot);
        }

        if (releasedSlots.Count == 0)
        {
            return 0;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (_notifier != null)
        {
            foreach (var slot in releasedSlots)
            {
                await _notifier.NotifySlotStatusChangedAsync(ParkingSlotDto.From(slot), cancellationToken);
            }
        }

        _logger?.LogInformation("Released {Count} expired reserved parking slot hold(s).", releasedSlots.Count);
        return releasedSlots.Count;
    }
}
