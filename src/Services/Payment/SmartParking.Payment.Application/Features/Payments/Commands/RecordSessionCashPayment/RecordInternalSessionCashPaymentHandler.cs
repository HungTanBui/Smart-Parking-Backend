using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Application.Features.Wallet.Commands.AuthorizeVehicleAutoPayment;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Payment.Application.Features.Payments.Commands.RecordSessionCashPayment;

/// <summary>
/// Handles <see cref="RecordInternalSessionCashPaymentCommand"/> idempotently by persisting a completed
/// wallet or cash transaction for the parking session, issuing a receipt, and broadcasting lot revenue updates.
/// </summary>
public class RecordInternalSessionCashPaymentHandler
    : IRequestHandler<RecordInternalSessionCashPaymentCommand, RecordInternalSessionCashPaymentResult>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IParkingLotGateway _parkingLotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISender? _sender;
    private readonly ILoyaltyAwardService? _loyaltyAwardService;
    private readonly IAuditTrail? _auditTrail;
    private readonly IWalletRepository? _walletRepository;
    private readonly IAuditActorOverride? _auditActor;
    private readonly ILogger<RecordInternalSessionCashPaymentHandler> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="RecordInternalSessionCashPaymentHandler"/>.
    /// </summary>
    /// <param name="paymentRepository">Payment repository.</param>
    /// <param name="parkingLotGateway">Parking gateway for lot revenue SignalR notifications.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="sender">Optional MediatR sender for best-effort receipt issuance.</param>
    /// <param name="loyaltyAwardService">Optional loyalty service.</param>
    /// <param name="auditTrail">Optional audit trail.</param>
    /// <param name="walletRepository">Stores wallet balances and transactions.</param>
    /// <param name="auditActor">Names the staff member who collected the fee on the audit rows of this internal call.</param>
    public RecordInternalSessionCashPaymentHandler(
        IPaymentRepository paymentRepository,
        IParkingLotGateway parkingLotGateway,
        IUnitOfWork unitOfWork,
        ILogger<RecordInternalSessionCashPaymentHandler> logger,
        ISender? sender = null,
        ILoyaltyAwardService? loyaltyAwardService = null,
        IAuditTrail? auditTrail = null,
        IWalletRepository? walletRepository = null,
        IAuditActorOverride? auditActor = null)
    {
        _auditActor = auditActor;
        _paymentRepository = paymentRepository;
        _parkingLotGateway = parkingLotGateway;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _sender = sender;
        _loyaltyAwardService = loyaltyAwardService;
        _auditTrail = auditTrail;
        _walletRepository = walletRepository;
    }

    /// <summary>
    /// Records the session fee payment if not already recorded, avoiding duplicates via unique order/type lookup.
    /// </summary>
    /// <param name="request">Internal payment recording request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created or existing payment identifier and deduplication flag.</returns>
    public async Task<RecordInternalSessionCashPaymentResult> Handle(
        RecordInternalSessionCashPaymentCommand request,
        CancellationToken cancellationToken)
    {
        if (request.Amount <= 0)
        {
            return new RecordInternalSessionCashPaymentResult(Guid.Empty, string.Empty, false);
        }

        var orderRef = request.SessionId.ToString();
        var existing = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(
            orderRef, PaymentType.SessionFee, cancellationToken);
        if (existing is { Count: > 0 })
        {
            var first = existing[0];
            return new RecordInternalSessionCashPaymentResult(first.Id, first.TransactionReference, true, first.PaymentMethod == PaymentMethod.Wallet);
        }

        var paidAtUtc = request.PaidAtUtc.HasValue
            ? DateTime.SpecifyKind(request.PaidAtUtc.Value, DateTimeKind.Utc)
            : DateTime.UtcNow;

        // Wallet and cash compete for the same unique session reference.
        var txnRef = "SESS_" + request.SessionId.ToString("N");
        var plate = string.IsNullOrWhiteSpace(request.LicensePlate) ? orderRef : request.LicensePlate.Trim();
        var info = $"Thu phí gửi xe tự động ({plate}) tại bãi {request.ParkingLotId}";
        if (request.StaffUserId is { } staffId && staffId != Guid.Empty)
        {
            info += $" · NV {staffId}";
            // The call comes from Session over internal gRPC without a user token: name the staff member who took
            // the money, or both audit rows of this payment would read "system".
            _auditActor?.Use(staffId, null);
        }

        var paidWithWallet = await TryDebitWalletAsync(request, plate, cancellationToken);
        var payment = PaymentTransaction.Create(
            transactionReference: txnRef,
            amount: request.Amount,
            orderInfo: info.Length > 255 ? info[..255] : info,
            paymentMethod: paidWithWallet ? PaymentMethod.Wallet : PaymentMethod.Cash,
            paymentType: PaymentType.SessionFee,
            orderReferenceId: orderRef,
            userId: request.OwnerUserId is { } ownerId && ownerId != Guid.Empty ? ownerId : null,
            lotId: request.ParkingLotId);

        payment.MarkAsCompleted(
            vnpayTransactionNo: txnRef,
            bankCode: paidWithWallet ? "WALLET" : "CASH",
            bankTranNo: null,
            cardType: paidWithWallet ? "WALLET_AUTO_CHECKOUT" : "CASH_AUTO_CHECKOUT",
            responseCode: "00",
            payDate: paidAtUtc);

        await _paymentRepository.AddAsync(payment, cancellationToken);
        var auditAction = paidWithWallet ? AuditActions.PaymentWalletAutoPay : AuditActions.PaymentCashRecord;
        _auditTrail?.Record(new AuditEntry(AuditModules.Payment, auditAction, "PaymentTransaction", payment.Id.ToString())
        {
            LotId = payment.LotId,
            After = new { amountVnd = payment.Amount, paymentId = payment.Id, autoRecordedOnCheckOut = true, method = payment.PaymentMethod.ToString() }
        });

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Saving auto cash payment for Session {OrderReferenceId} failed; re-checking idempotency.", orderRef);
            var concurrent = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(
                orderRef, PaymentType.SessionFee, cancellationToken);
            if (concurrent is { Count: > 0 })
            {
                var first = concurrent[0];
                return new RecordInternalSessionCashPaymentResult(first.Id, first.TransactionReference, true, first.PaymentMethod == PaymentMethod.Wallet);
            }

            throw;
        }

        if (_loyaltyAwardService != null && payment.UserId.HasValue)
        {
            await _loyaltyAwardService.AwardForPaymentAsync(payment, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation(
            "Recorded session payment {PaymentId} of {Amount} VND for Session {SessionId} at Lot {LotId}.",
            payment.Id, request.Amount, request.SessionId, request.ParkingLotId);

        await ReceiptIssuanceHelper.TryIssueReceiptAsync(
            _sender,
            _logger,
            new CreateReceiptCommand(
                PaymentId: payment.Id,
                PayerName: paidWithWallet ? null : "Khách thanh toán tại cổng",
                Notes: null,
                ActorId: request.StaffUserId is { } actor && actor != Guid.Empty ? actor : null),
            cancellationToken);

        try
        {
            await _parkingLotGateway.NotifyLotRevenueChangedAsync(request.ParkingLotId, paidWithWallet ? "wallet_payment" : "cash_payment", cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Best-effort lot revenue notification failed for auto session payment {PaymentId}.", payment.Id);
        }

        return new RecordInternalSessionCashPaymentResult(payment.Id, payment.TransactionReference, false, paidWithWallet);
    }

    /// <summary>Stages an eligible wallet debit for the same commit as the session payment.</summary>
    /// <param name="request">Final fee and verified consent.</param>
    /// <param name="plate">Plate shown in wallet history.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when a wallet debit was staged.</returns>
    private async Task<bool> TryDebitWalletAsync(
        RecordInternalSessionCashPaymentCommand request, string plate, CancellationToken cancellationToken)
    {
        if (!request.TryWallet || request.OwnerUserId is not { } ownerId || ownerId == Guid.Empty || _walletRepository == null)
            return false;

        var wallet = await _walletRepository.GetByUserIdAsync(ownerId, cancellationToken);
        if (wallet == null || !await VehicleAutoPaymentPolicy.CanCoverFeeAsync(wallet, request.Amount, _walletRepository, cancellationToken))
            return false;

        var balanceBefore = wallet.Balance;
        wallet.Deduct(request.Amount);
        await _walletRepository.UpdateAsync(wallet, cancellationToken);
        await _walletRepository.AddTransactionAsync(WalletTransaction.CreatePayment(
            wallet.Id, ownerId, request.Amount, balanceBefore,
            $"Tự động thanh toán phí gửi xe ({plate})", request.SessionId.ToString()), cancellationToken);
        return true;
    }
}
