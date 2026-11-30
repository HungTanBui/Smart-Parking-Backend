using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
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

    /// <summary>
    /// Initializes a new instance of <see cref="SessionPaymentGrpcGateway"/>.
    /// </summary>
    /// <param name="client">Payment gRPC client.</param>
    /// <param name="logger">Logger instance.</param>
    public SessionPaymentGrpcGateway(
        PaymentGrpc.PaymentGrpcClient client,
        ILogger<SessionPaymentGrpcGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<SessionPaymentRecordResult> RecordSessionCashPaymentSafeAsync(
        Guid sessionId,
        Guid parkingLotId,
        long amountVnd,
        Guid? staffUserId,
        Guid? ownerUserId,
        string? licensePlate,
        DateTime paidAtUtc,
        CancellationToken cancellationToken = default)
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
                    PaidAtUtc = DateTime.SpecifyKind(paidAtUtc, DateTimeKind.Utc).ToString("O")
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return SessionPaymentRecordResult.Recorded(response.AlreadyRecorded);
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
