using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Grpc;

/// <summary>Validates or applies an idempotent release of a wrong-slot vehicle's assigned parking space.</summary>
/// <param name="LotId">Lot containing both slots.</param>
/// <param name="OriginalSlotId">Slot originally assigned to the vehicle.</param>
/// <param name="MisplacedSlotCode">Slot where staff observed the vehicle.</param>
/// <param name="Plate">Plate of the vehicle.</param>
/// <param name="ViolationId">Durable operation identifier allocated by Session.</param>
/// <param name="ValidateOnly">Whether to return the actual slot without committing changes.</param>
public sealed record ReleaseWrongSlotCommand(Guid LotId, Guid OriginalSlotId, string MisplacedSlotCode,
    string Plate, Guid ViolationId, bool ValidateOnly) : IRequest<WrongSlotReleaseResult>;

/// <summary>Outcome of validating or committing a wrong-slot release.</summary>
public sealed record WrongSlotReleaseResult(bool Success, string Message, Guid? MisplacedSlotId = null);

/// <summary>Updates the two slots and their status history in the same Parking transaction.</summary>
public sealed class ReleaseWrongSlotHandler(
    IParkingSlotRepository slots, IUnitOfWork unitOfWork, ILotStatusChangedNotifier notifier)
    : IRequestHandler<ReleaseWrongSlotCommand, WrongSlotReleaseResult>
{
    /// <summary>Checks slot ownership and commits the status changes. The row versions protect concurrent writes.</summary>
    /// <param name="request">Release operation and the two slots.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The result and identity of the actual slot.</returns>
    public async Task<WrongSlotReleaseResult> Handle(ReleaseWrongSlotCommand request, CancellationToken cancellationToken)
    {
        var operation = $"WrongSlotRelease:{request.ViolationId:D}";
        var original = await slots.GetInLotAsync(request.LotId, request.OriginalSlotId, cancellationToken);
        var actual = await slots.GetByCodeInLotAsync(request.LotId, request.MisplacedSlotCode, cancellationToken);
        if (!request.ValidateOnly &&
            await slots.HasStatusHistoryAsync(request.OriginalSlotId, operation, cancellationToken))
        {
            // A response or notification may have failed after the original commit.
            if (actual != null)
                await notifier.NotifySlotStatusChangedAsync(ParkingSlotDto.From(actual, includePlate: true), cancellationToken);
            if (original != null)
                await notifier.NotifySlotStatusChangedAsync(ParkingSlotDto.From(original, includePlate: true), cancellationToken);
            return new(true, "Đã gỡ ô đỗ.", actual?.Id);
        }

        if (original == null || actual == null || original.Id == actual.Id || !original.IsActive || !actual.IsActive)
            return new(false, "Không tìm thấy hai ô đỗ hợp lệ trong bãi.");
        if (original.Status != SlotStatus.Occupied || original.PendingStatus.HasValue ||
            original.ReservedByReservationId.HasValue || original.ReservedByUserId.HasValue ||
            PlateKey(original.CurrentPlateNumber) != PlateKey(request.Plate))
            return new(false, "Ô được cấp đã đổi trạng thái, có giữ chỗ hoặc đang có xe khác.");
        if (request.ValidateOnly)
            return new(true, "Đã đối chiếu hai ô đỗ.", actual.Id);

        original.UpdateStatus(SlotStatus.Available);
        await slots.AddStatusHistoryAsync(SlotStatusHistory.Create(original.Id,
            SlotStatus.Occupied, SlotStatus.Available, operation, "SessionService", request.Plate), cancellationToken);
        var claimActual = actual.Status == SlotStatus.Available;
        if (claimActual)
        {
            actual.UpdateStatus(SlotStatus.Occupied, request.Plate);
            await slots.AddStatusHistoryAsync(SlotStatusHistory.Create(actual.Id,
                SlotStatus.Available, SlotStatus.Occupied, operation, "SessionService", request.Plate), cancellationToken);
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await notifier.NotifySlotStatusChangedAsync(ParkingSlotDto.From(original, includePlate: true), cancellationToken);
        if (claimActual)
            await notifier.NotifySlotStatusChangedAsync(ParkingSlotDto.From(actual, includePlate: true), cancellationToken);
        return new(true, "Đã gỡ ô đỗ.", actual.Id);
    }

    /// <summary>Normalizes a plate for ownership comparison.</summary>
    /// <param name="plate">Recorded or reported plate.</param>
    /// <returns>Uppercase letters and digits of the plate.</returns>
    private static string PlateKey(string? plate) =>
        string.Concat((plate ?? string.Empty).Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
