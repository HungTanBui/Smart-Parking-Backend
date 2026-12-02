using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;

namespace SmartParking.Session.Application.Features.Violations;

/// <summary>
/// Best-effort cleanup that cancels any pending violation relocation order and releases its penalty slot hold
/// when a session checks out before physical relocation occurred.
/// </summary>
internal static class PendingViolationCheckoutCleanup
{
    private const string CheckoutCancelReason = "Xe đã ra trước khi di dời";

    /// <summary>
    /// Cancels all <see cref="Domain.Enums.ViolationRelocationStatus.PendingRelocation"/> records of
    /// <paramref name="session"/> and releases their penalty slot holds in Parking. Never throws.
    /// </summary>
    /// <param name="violationRepository">Optional violation repository.</param>
    /// <param name="parkingLotGateway">Parking gRPC gateway.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Diagnostic logger.</param>
    /// <param name="session">Checked-out parking session.</param>
    /// <param name="staffId">Operator user ID if available.</param>
    /// <param name="staffName">Operator name if available.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static async Task CancelPendingOnCheckoutAsync(
        ISlotViolationRepository? violationRepository,
        IParkingLotGrpcGateway parkingLotGateway,
        IUnitOfWork unitOfWork,
        ILogger logger,
        ParkingSession session,
        Guid? staffId,
        string? staffName,
        CancellationToken cancellationToken)
    {
        if (violationRepository == null)
        {
            return;
        }

        try
        {
            var pendingViolations = await violationRepository.ListPendingBySessionAsync(session.Id, cancellationToken);
            if (pendingViolations.Count == 0)
            {
                return;
            }

            foreach (var violation in pendingViolations)
            {
                violation.Cancel(
                    staffId ?? Guid.Empty,
                    string.IsNullOrWhiteSpace(staffName) ? "Hệ thống" : staffName,
                    CheckoutCancelReason);
                await violationRepository.UpdateAsync(violation, cancellationToken);

                try
                {
                    var releaseResult = await parkingLotGateway.ReleasePenaltyHoldAsync(
                        violation.ParkingLotId,
                        violation.TargetPenaltySlotId,
                        cancellationToken);

                    if (!releaseResult.Success)
                    {
                        logger.LogWarning(
                            "ReleasePenaltyHold returned false after checkout for Violation={ViolationId}, Slot={SlotId}: {Message}",
                            violation.Id, violation.TargetPenaltySlotId, releaseResult.Message);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    logger.LogWarning(
                        ex,
                        "Failed to release penalty hold after checkout for Violation={ViolationId}, Slot={SlotId}.",
                        violation.Id, violation.TargetPenaltySlotId);
                }
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                ex,
                "Best-effort cancellation of pending violations after checkout failed for Session={SessionId}.",
                session.Id);
        }
    }
}
