using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Entities;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Session.Infrastructure.GrpcClients;

/// <summary>
/// gRPC client invoking Payment Service (:5107) to automatically record completed check-out fees into lot revenue.
/// </summary>
public class SessionPaymentGrpcGateway : ISessionPaymentGateway
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    private readonly PaymentGrpc.PaymentGrpcClient _client;
    private readonly ILogger<SessionPaymentGrpcGateway> _logger;
    private readonly IVehicleGrpcGateway? _vehicles;

    /// <summary>
    /// Initializes a new instance of <see cref="SessionPaymentGrpcGateway"/>.
    /// </summary>
    /// <param name="client">Payment gRPC client.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="vehicles">Looks up the vehicle's current consent and owner.</param>
    public SessionPaymentGrpcGateway(
        PaymentGrpc.PaymentGrpcClient client,
        ILogger<SessionPaymentGrpcGateway> logger,
        IVehicleGrpcGateway? vehicles = null)
    {
        _client = client;
        _logger = logger;
        _vehicles = vehicles;
    }

    /// <inheritdoc/>
    public Task<SessionPaymentRecordResult> RecordSessionCashPaymentSafeAsync(
        Guid sessionId,
        Guid parkingLotId,
        long amountVnd,
        Guid? staffUserId,
        Guid? ownerUserId,
        string? licensePlate,
        DateTime paidAtUtc,
        CancellationToken cancellationToken = default) =>
        RecordPaymentAsync(sessionId, parkingLotId, amountVnd, staffUserId, ownerUserId, licensePlate, paidAtUtc, false, cancellationToken);

    /// <inheritdoc/>
    public async Task<bool> HasVehicleAutoPayConsentAsync(ParkingSession session, CancellationToken cancellationToken)
    {
        return session.IsVehicleAutoPaymentCandidate && await HasRegisteredConsentAsync(session, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> CanAutoPayEstimateAsync(ParkingSession session, long estimatedFeeVnd, CancellationToken cancellationToken)
    {
        if (estimatedFeeVnd <= 0 || session.OwnerUserId is not { } ownerId || ownerId == Guid.Empty
            || !await HasRegisteredConsentAsync(session, cancellationToken))
            return false;

        try
        {
            var response = await _client.CanAutoPaySessionFeeAsync(
                new CanAutoPaySessionFeeRequest { OwnerUserId = ownerId.ToString(), AmountVnd = estimatedFeeVnd },
                deadline: DateTime.UtcNow.Add(CallTimeout), cancellationToken: cancellationToken);
            return response.Eligible;
        }
        catch (RpcException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug(ex, "Skipping Auto-pay preview for session {SessionId}.", session.Id);
            return false;
        }
    }

    /// <summary>Checks current consent against the vehicle and owner recorded at entry.</summary>
    /// <param name="session">Session with the registered vehicle.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the current registration matches and Auto-pay is enabled.</returns>
    private async Task<bool> HasRegisteredConsentAsync(ParkingSession session, CancellationToken cancellationToken)
    {
        if (_vehicles == null || session.OwnerUserId == null || string.IsNullOrEmpty(session.RegisteredVehicleId))
            return false;

        var vehicle = await _vehicles.GetVehicleByPlateAsync(session.EntryLicensePlate, cancellationToken);
        return vehicle is { AutoPayment: true }
            && vehicle.OwnerUserId == session.OwnerUserId && vehicle.VehicleId == session.RegisteredVehicleId;
    }

    /// <inheritdoc/>
    public async Task<SessionPaymentRecordResult> RecordRegisteredSessionPaymentAsync(
        ParkingSession session, CancellationToken cancellationToken)
    {
        var tryWallet = await HasVehicleAutoPayConsentAsync(session, cancellationToken);
        return await RecordPaymentAsync(session.Id, session.ParkingLotId, session.TotalFeeVnd,
            session.CheckOutStaffId, session.OwnerUserId, session.EntryLicensePlate,
            session.ExitTimeUtc ?? DateTime.UtcNow, tryWallet, cancellationToken);
    }

    /// <summary>Records a finalized session fee through Payment Service.</summary>
    /// <param name="sessionId">Completed session identifier.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="amountVnd">Final fee.</param>
    /// <param name="staffUserId">Staff member confirming the exit.</param>
    /// <param name="ownerUserId">Registered owner.</param>
    /// <param name="licensePlate">Vehicle plate.</param>
    /// <param name="paidAtUtc">Check-out timestamp.</param>
    /// <param name="tryWallet">Whether the vehicle has current Auto-pay consent.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The authoritative payment outcome.</returns>
    private async Task<SessionPaymentRecordResult> RecordPaymentAsync(
        Guid sessionId, Guid parkingLotId, long amountVnd, Guid? staffUserId, Guid? ownerUserId,
        string? licensePlate, DateTime paidAtUtc, bool tryWallet, CancellationToken cancellationToken)
    {
        if (sessionId == Guid.Empty || parkingLotId == Guid.Empty || amountVnd <= 0)
        {
            return SessionPaymentRecordResult.NonTransientFailure("SessionId, ParkingLotId, or positive amount is missing.");
        }

        try
        {
            var response = await _client.RecordSessionCashPaymentAsync(
                new RecordSessionCashPaymentRequest
                {
                    SessionId = sessionId.ToString(),
                    ParkingLotId = parkingLotId.ToString(),
                    Amount = amountVnd,
                    StaffUserId = staffUserId?.ToString() ?? string.Empty,
                    OwnerUserId = ownerUserId?.ToString() ?? string.Empty,
                    LicensePlate = licensePlate ?? string.Empty,
                    TryWallet = tryWallet,
                    PaidAtUtc = DateTime.SpecifyKind(paidAtUtc, DateTimeKind.Utc).ToString("O")
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return SessionPaymentRecordResult.Recorded(response.AlreadyRecorded, response.PaidWithWallet);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.InvalidArgument or StatusCode.FailedPrecondition)
        {
            _logger.LogWarning(ex, "Payment Service rejected auto session payment for Session={SessionId}: {Detail}", sessionId, ex.Status.Detail);
            return SessionPaymentRecordResult.NonTransientFailure(ex.Status.Detail);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "PaymentGrpc.RecordSessionCashPayment failed for Session={SessionId}; will retry via outbox.", sessionId);
            return SessionPaymentRecordResult.TransientFailure(ex.Message);
        }
    }
}
