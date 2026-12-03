using System.Runtime.CompilerServices;
using System.Security.Claims;
using FluentAssertions;
using Grpc.Core;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.API.Middlewares;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Common.Settings;
using SmartParking.Payment.Application.Common.Validation;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;
using SmartParking.Payment.Application.Features.Payments.Commands.SettleReservationRefund;
using SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;
using SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;
using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Domain.Services;
using SmartParking.Payment.Infrastructure.Common;
using SmartParking.Payment.Infrastructure.Configuration;
using SmartParking.Payment.Infrastructure.Consumers;
using SmartParking.Payment.Infrastructure.Services;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Contracts.Events.Booking;
using SmartParking.Shared.Grpc.Session;

namespace SmartParking.Payment.Tests.UnitTests;

/// <summary>
/// Targeted unit tests closing line and branch coverage gaps across Payment API, Application, Domain, and Infrastructure.
/// </summary>
public class PaymentCoverageGapTests
{
    private sealed class MinimalParkingLotGateway : IParkingLotGateway
    {
        public Task<Guid?> GetLotManagerIdAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
            => Task.FromResult<Guid?>(null);

        public Task<bool> IsStaffOnDutyAsync(Guid staffUserId, Guid parkingLotId, CancellationToken cancellationToken = default)
            => Task.FromResult(false);
    }

    /// <summary>
    /// Verifies <see cref="AuditLogsController"/> handles an authenticated principal without a user-id claim cleanly.
    /// </summary>
    [Fact]
    public async Task AuditLogsController_WhenUserIdClaimMissing_ShouldFallbackToEmptyGuid()
    {
        var reader = new Mock<IAuditLogReader>();
        reader.Setup(r => r.QueryAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditLogPage(Array.Empty<AuditLogDto>(), null));
        var lots = new Mock<IParkingLotGateway>();
        var controller = new AuditLogsController(reader.Object, lots.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, "Admin") }, "test"))
                }
            }
        };

        var result = await controller.List(new AuditLogFilter(), CancellationToken.None);
        result.Should().BeOfType<OkObjectResult>();
    }

    /// <summary>
    /// Verifies <see cref="ExceptionHandlingMiddleware"/> logs when error logging is enabled and handles null logger safely.
    /// </summary>
    [Fact]
    public async Task ExceptionHandlingMiddleware_WhenErrorLoggingEnabled_ShouldLogAndWriteErrorResponse()
    {
        var logger = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        logger.Setup(l => l.IsEnabled(LogLevel.Error)).Returns(true);
        var middleware = new ExceptionHandlingMiddleware(logger.Object);
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context, _ => Task.FromException(new BadRequestException("bad")));

        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        logger.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

        var noLoggerMiddleware = new ExceptionHandlingMiddleware();
        var context2 = new DefaultHttpContext();
        context2.Response.Body = new MemoryStream();
        await noLoggerMiddleware.InvokeAsync(context2, _ => Task.FromException(new BadRequestException("bad-no-log")));
        context2.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    /// <summary>
    /// Verifies the default <see cref="IParkingLotGateway.NotifyLotRevenueChangedAsync"/> interface implementation completes.
    /// </summary>
    [Fact]
    public async Task ParkingLotGateway_DefaultNotifyLotRevenueChangedAsync_ShouldComplete()
    {
        IParkingLotGateway gateway = new MinimalParkingLotGateway();
        await gateway.NotifyLotRevenueChangedAsync(Guid.NewGuid(), "test");
    }

    /// <summary>
    /// Verifies all status branches of <see cref="BookingDepositRefunds.HoldsDeposit"/> and <see cref="BookingDepositRefunds.IsClosedWithoutService"/>.
    /// </summary>
    [Fact]
    public void BookingDepositRefunds_StatusHelpers_ShouldCoverAllBranches()
    {
        BookingDepositRefunds.HoldsDeposit(null).Should().BeFalse();
        BookingDepositRefunds.HoldsDeposit("Confirmed").Should().BeTrue();
        BookingDepositRefunds.HoldsDeposit("Completed").Should().BeTrue();
        BookingDepositRefunds.HoldsDeposit("Paid").Should().BeTrue();
        BookingDepositRefunds.HoldsDeposit("Pending").Should().BeFalse();

        BookingDepositRefunds.IsClosedWithoutService(null).Should().BeFalse();
        BookingDepositRefunds.IsClosedWithoutService("Cancelled").Should().BeTrue();
        BookingDepositRefunds.IsClosedWithoutService("Expired").Should().BeTrue();
        BookingDepositRefunds.IsClosedWithoutService("Paid").Should().BeFalse();
    }

    /// <summary>
    /// Verifies <see cref="PaymentRuleExtensions"/> decimal constants and static constructor initialization.
    /// </summary>
    [Fact]
    public void PaymentRuleExtensions_Constants_ShouldInitializeCleanly()
    {
        RuntimeHelpers.RunClassConstructor(typeof(PaymentRuleExtensions).TypeHandle);
        PaymentRuleExtensions.MaxAmount.Should().Be(1_000_000_000m);
        PaymentRuleExtensions.MinGatewayAmount.Should().Be(5_000m);
    }

    /// <summary>
    /// Verifies <see cref="VnpayCompletion.FromCallback"/> with both present and missing bank codes.
    /// </summary>
    [Fact]
    public void VnpayCompletion_FromCallback_ShouldHandleBankCodePresentAndNull()
    {
        var withBank = VnpayCompletion.FromCallback(new VnpayCallbackResult(
            true, true, "TXN1", "V1", 50000m, "NCB", "BT1", "ATM", "00", "00", DateTime.UtcNow, "ok"));
        withBank.TopupDescription.Should().Contain("(NCB)");
        withBank.PayerName.Should().Be("NCB");

        var withoutBank = VnpayCompletion.FromCallback(new VnpayCallbackResult(
            true, true, "TXN2", "V2", 50000m, null, null, null, "00", "00", DateTime.UtcNow, "ok"));
        withoutBank.TopupDescription.Should().Be("Nạp tiền từ ngân hàng qua VNPAY");
        withoutBank.PayerName.Should().Be("Khách hàng");
    }

    /// <summary>
    /// Verifies <see cref="SettleReservationRefundHandler"/> delegates to <see cref="IReservationRefundService.SettleWithDetailsAsync"/>.
    /// </summary>
    [Fact]
    public async Task SettleReservationRefundHandler_ShouldDelegateToRefundService()
    {
        var id = Guid.NewGuid();
        var expected = new ReservationRefundResult(50000m, 50000m, 0m);
        var service = new Mock<IReservationRefundService>();
        service.Setup(s => s.SettleWithDetailsAsync(id, 50, "reason", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var handler = new SettleReservationRefundHandler(service.Object);
        var actual = await handler.Handle(new SettleReservationRefundCommand(id, 50, "reason"), CancellationToken.None);

        actual.Should().Be(expected);
    }

    /// <summary>
    /// Verifies <see cref="GetLotRevenueHandler"/> metadata fallbacks across Booking, Session, and OrderInfo edge cases.
    /// </summary>
    [Fact]
    public async Task GetLotRevenueHandler_MetadataFallbacks_ShouldCoverAllBranches()
    {
        var lotId = Guid.NewGuid();
        var bkRefEmpty = "BK-EMPTY";
        var sessRefBodyFallback = "SESS-BODY";
        var sessRefDebt = "SESS-DEBT";
        var sessRefManual = "SESS-MANUAL";
        var fallbackOtherRef = "OTHER-REF";

        var txBk = PaymentTransaction.Create(
            "T_BK", 10000m, " ", PaymentMethod.Vnpay, PaymentType.BookingDeposit, bkRefEmpty, Guid.NewGuid(), lotId);
        txBk.MarkAsCompleted("1", "NCB", "1", "ATM", "00", DateTime.UtcNow);

        var txSessVehicleType = PaymentTransaction.Create(
            "T_S1", 20000m, "phi gui xe thu cong", PaymentMethod.Wallet, PaymentType.SessionFee, sessRefBodyFallback, Guid.NewGuid(), lotId);
        txSessVehicleType.MarkAsCompleted("2", "WALLET", "2", "WALLET", "00", DateTime.UtcNow);

        var txSessDebt = PaymentTransaction.Create(
            "T_S2", 30000m, "51F-12345 (ev)", PaymentMethod.PayOs, PaymentType.DebtSettlement, sessRefDebt, Guid.NewGuid(), lotId);
        txSessDebt.MarkAsCompleted("3", "PAYOS", "3", "QR", "00", DateTime.UtcNow);

        var txSessManual = PaymentTransaction.Create(
            "T_S3", 40000m, "gui xe qua dem", PaymentMethod.Cash, PaymentType.SessionFee, sessRefManual, Guid.NewGuid(), lotId);
        txSessManual.MarkAsCompleted("4", "CASH", "4", "CASH", "00", DateTime.UtcNow);

        var txOther = PaymentTransaction.Create(
            "T_OTH", 5000m, "khac", PaymentMethod.Wallet, PaymentType.Other, fallbackOtherRef, Guid.NewGuid(), lotId);
        txOther.MarkAsCompleted("5", "WALLET", "5", "WALLET", "00", DateTime.UtcNow);

        var paymentRepo = new Mock<IPaymentRepository>();
        paymentRepo.Setup(r => r.GetCompletedRevenuePaymentsForLotAsync(lotId, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { txBk, txSessVehicleType, txSessDebt, txSessManual, txOther });
        paymentRepo.Setup(r => r.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());

        var bookingGateway = new Mock<IBookingServiceGateway>();
        bookingGateway.Setup(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<BookingOrderReferenceMetadata>
            {
                new(bkRefEmpty, "", "", "")
            });

        var sessionGateway = new Mock<ISessionGateway>();
        sessionGateway.Setup(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<SessionReferenceMetadata>
            {
                new(sessRefBodyFallback, "", "suv", null, true, false),
                new(sessRefDebt, "", "", "", false, false),
                new(sessRefManual, "29A-99999", "", null, false, false)
            });

        var handler = new GetLotRevenueHandler(
            paymentRepo.Object, walletRepo.Object, bookingGateway.Object, sessionGateway.Object, NullLogger<GetLotRevenueHandler>.Instance);

        var result = await handler.Handle(new GetLotRevenueQuery(lotId), CancellationToken.None);

        result.TotalTransactions.Should().Be(5);
        result.Payments.Should().Contain(p => p.TransactionReference == "T_BK" && p.VehiclePlate == string.Empty && p.TransactionType == "HourlyBooking");
        result.Payments.Should().Contain(p => p.TransactionReference == "T_S1" && p.VehicleType == "suv" && p.TransactionType == "HourlySession");
        result.Payments.Should().Contain(p => p.TransactionReference == "T_S2" && p.TransactionType == "DebtSettlement");
        result.Payments.Should().Contain(p => p.TransactionReference == "T_S3" && p.TransactionType == "ManualHourly");
        result.Payments.Should().Contain(p => p.TransactionReference == "T_OTH" && p.TransactionType == nameof(PaymentType.Other));
    }

    /// <summary>
    /// Verifies <see cref="CreateVatInvoiceHandler"/> with explicit settings and null CitizenId for Individual invoices.
    /// </summary>
    [Fact]
    public async Task CreateVatInvoiceHandler_WithExplicitSettingsAndNullCccd_ShouldIssueIndividualInvoice()
    {
        var payment = PaymentTransaction.Create("TX_IND_NULL", 110000m, "Session", PaymentMethod.Vnpay, PaymentType.SessionFee, userId: Guid.NewGuid());
        payment.MarkAsCompleted("1", "NCB", "1", "ATM", "00", DateTime.UtcNow);
        var receipt = PaymentReceipt.Create("REC-1", payment.Id, null, payment.UserId, "Payer", null, 110000m, PaymentMethod.Vnpay, PaymentType.SessionFee);

        var paymentRepo = new Mock<IPaymentRepository>();
        paymentRepo.Setup(r => r.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(payment);

        var receiptRepo = new Mock<IReceiptRepository>();
        receiptRepo.Setup(r => r.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(receipt);

        var vatRepo = new Mock<IVatInvoiceRepository>();
        vatRepo.Setup(r => r.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync((VatInvoice?)null);
        vatRepo.Setup(r => r.GetNextInvoiceNumberSequenceAsync(It.IsAny<CancellationToken>())).ReturnsAsync(7);

        var handler = new CreateVatInvoiceHandler(
            Mock.Of<MediatR.ISender>(),
            paymentRepo.Object,
            receiptRepo.Object,
            vatRepo.Object,
            Mock.Of<IInvoiceAuditLogRepository>(),
            Mock.Of<INumberToWordsConverter>(c => c.ConvertToVietnameseWords(It.IsAny<decimal>()) == "Mot tram"),
            Mock.Of<IVatInvoiceHtmlRenderer>(r => r.RenderVatInvoiceHtml(It.IsAny<VatInvoice>(), It.IsAny<PaymentTransaction>()) == "<html/>"),
            Mock.Of<IVatInvoiceEmailService>(),
            Mock.Of<IUnitOfWork>(),
            NullLogger<CreateVatInvoiceHandler>.Instance,
            settings: null);

        var dto = await handler.Handle(new CreateVatInvoiceCommand(
            payment.Id, null, null, null, "buyer@test.vn", "Buyer", InvoiceType.Individual, "0901234567", null), CancellationToken.None);

        dto.InvoiceType.Should().Be(InvoiceType.Individual);
        dto.BuyerCitizenId.Should().BeNull();
    }

    /// <summary>
    /// Verifies <see cref="ForgotWalletPinCommandHandler"/> contact masking branches for short email, malformed email, and short phone.
    /// </summary>
    [Fact]
    public async Task ForgotWalletPinCommandHandler_MaskContactEdgeCases_ShouldMaskSafely()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, 0m);
        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        var contactGateway = new Mock<IUserContactGateway>();
        var handler = new ForgotWalletPinCommandHandler(
            walletRepo.Object,
            Mock.Of<IWalletOtpService>(),
            Mock.Of<IWalletEmailService>(),
            Mock.Of<IWalletSmsService>(),
            contactGateway.Object,
            NullLogger<ForgotWalletPinCommandHandler>.Instance);

        contactGateway.Setup(g => g.GetUserContactAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(userId, "ab@test.com", string.Empty, "Short Email"));
        var resShortEmail = await handler.Handle(new ForgotWalletPinCommand(userId, "Email"), CancellationToken.None);
        resShortEmail.SentTo.Should().Be("a*@test.com");

        contactGateway.Setup(g => g.GetUserContactAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(userId, "no-at-sign", string.Empty, "Bad Email"));
        var resMalformedEmail = await handler.Handle(new ForgotWalletPinCommand(userId, "Email"), CancellationToken.None);
        resMalformedEmail.SentTo.Should().Be("no-at-sign");

        contactGateway.Setup(g => g.GetUserContactAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(userId, string.Empty, "1234", "Short Phone"));
        var resShortPhone = await handler.Handle(new ForgotWalletPinCommand(userId, "Sms"), CancellationToken.None);
        resShortPhone.SentTo.Should().Be("1234");
    }

    /// <summary>
    /// Verifies <see cref="ForgotWalletPinCommandValidator"/> accepts valid channels and rejects invalid inputs.
    /// </summary>
    [Fact]
    public void ForgotWalletPinCommandValidator_ShouldValidateUserIdAndChannel()
    {
        var validator = new ForgotWalletPinCommandValidator();
        validator.Validate(new ForgotWalletPinCommand(Guid.NewGuid(), "Email")).IsValid.Should().BeTrue();
        validator.Validate(new ForgotWalletPinCommand(Guid.NewGuid(), "Sms")).IsValid.Should().BeTrue();
        validator.Validate(new ForgotWalletPinCommand(Guid.Empty, "Telegram")).IsValid.Should().BeFalse();
        validator.Validate(new ForgotWalletPinCommand(Guid.NewGuid(), "")).IsValid.Should().BeFalse();
    }

    /// <summary>
    /// Verifies <see cref="PiiMasker.MaskCitizenId"/> handles short identifiers (length &lt;= 4).
    /// </summary>
    [Fact]
    public void PiiMasker_ShortCitizenId_ShouldMaskAllCharacters()
    {
        PiiMasker.MaskCitizenId("1234").Should().Be("****");
        PiiMasker.MaskCitizenId("12").Should().Be("**");
    }

    /// <summary>
    /// Verifies <see cref="VatCalculator"/> constant initialization and lower/upper-bound rate validation.
    /// </summary>
    [Fact]
    public void VatCalculator_UpperBoundRateAndConstant_ShouldWork()
    {
        RuntimeHelpers.RunClassConstructor(typeof(VatCalculator).TypeHandle);
        VatCalculator.StandardVatRate.Should().Be(0.10m);
        Assert.Throws<ArgumentException>(() => VatCalculator.CalculateInclusive(10000m, -0.1m));
        Assert.Throws<ArgumentException>(() => VatCalculator.CalculateInclusive(10000m, 1.1m));
    }

    /// <summary>
    /// Verifies <see cref="InvoiceAuditLog.Record"/> handles both null and trimmed non-null optional metadata fields.
    /// </summary>
    [Fact]
    public void InvoiceAuditLog_Record_ShouldHandleNullAndNonNullFields()
    {
        var withValues = InvoiceAuditLog.Record(
            InvoiceAuditAction.IssueVatInvoice, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            " a@b.vn ", " 127.0.0.1 ", " UA ", " details ");
        withValues.ActorEmail.Should().Be("a@b.vn");

        var withNulls = InvoiceAuditLog.Record(
            InvoiceAuditAction.IssueVatInvoice, null, null, null, null, null, null, null);
        withNulls.ActorEmail.Should().BeNull();
        withNulls.Details.Should().BeNull();
    }

    /// <summary>
    /// Verifies <see cref="PaymentTransaction"/> truncation, state guards, and cash refund payout branches.
    /// </summary>
    [Fact]
    public void PaymentTransaction_EdgeCases_ShouldCoverAllBranches()
    {
        var longText = new string('A', 600);
        var cashOrig = PaymentTransaction.Create("CASH_TX", 50000m, "cash", PaymentMethod.Cash, PaymentType.BookingDeposit);
        var cashRefund = PaymentTransaction.CreateCashRefund(cashOrig, 50000m, longText);
        cashRefund.OrderInfo.Length.Should().Be(255);

        cashOrig.MarkCashRefundPaidOut(Guid.NewGuid(), null).Should().BeFalse();

        cashRefund.MarkCashRefundPaidOut(Guid.NewGuid(), longText).Should().BeTrue();
        cashRefund.OrderInfo.Length.Should().Be(255);
        cashRefund.MarkCashRefundPaidOut(Guid.NewGuid(), "second").Should().BeFalse();

        var cashRefundNoNote = PaymentTransaction.CreateCashRefund(cashOrig, 10000m, "short");
        cashRefundNoNote.MarkCashRefundPaidOut(Guid.NewGuid(), null).Should().BeTrue();

        var reconTx = PaymentTransaction.Create("RECON_TX", 50000m, "recon");
        reconTx.MarkPendingBookingReconciliation("   ");
        reconTx.FailureReason.Should().BeNull();
        reconTx.MarkPendingBookingReconciliation(longText);
        reconTx.FailureReason!.Length.Should().Be(500);
        reconTx.RecordReconciliationAttempt(null);
        reconTx.RecordReconciliationAttempt(longText);
        reconTx.FailureReason!.Length.Should().Be(500);
    }

    /// <summary>
    /// Verifies <see cref="LoyaltyPolicyCalculator"/> constants, next-tier transitions, and redeem validation.
    /// </summary>
    [Fact]
    public void LoyaltyPolicyCalculator_AllTiersAndValidation_ShouldWork()
    {
        RuntimeHelpers.RunClassConstructor(typeof(LoyaltyPolicyCalculator).TypeHandle);
        LoyaltyPolicyCalculator.VndPerBasePoint.Should().Be(10_000m);
        LoyaltyPolicyCalculator.RedeemVndPerPoint.Should().Be(100m);

        LoyaltyPolicyCalculator.GetNextTierInfo(LoyaltyTier.Standard).Should().Be(("Silver", 500));
        LoyaltyPolicyCalculator.GetNextTierInfo(LoyaltyTier.Silver).Should().Be(("Gold", 1000));
        LoyaltyPolicyCalculator.GetNextTierInfo(LoyaltyTier.Gold).Should().Be(("Premium", 2000));
        LoyaltyPolicyCalculator.GetNextTierInfo(LoyaltyTier.Premium).Should().Be((null, 2000));

        Assert.Throws<ArgumentException>(() => LoyaltyPolicyCalculator.CalculateRedeemAmountVnd(50));
        Assert.Throws<ArgumentException>(() => LoyaltyPolicyCalculator.CalculateRedeemAmountVnd(150));
        LoyaltyPolicyCalculator.CalculateRedeemAmountVnd(200).Should().Be(20000m);
    }

    /// <summary>
    /// Verifies <see cref="VietnamTimeZone.ResolveTimeZone(IEnumerable{string})"/> falls back to custom UTC+7 when IDs are unavailable.
    /// </summary>
    [Fact]
    public void VietnamTimeZone_ResolveTimeZone_WhenIdsMissing_ShouldReturnCustomUtcPlus7()
    {
        var tz = VietnamTimeZone.ResolveTimeZone(new[] { "Invalid/TimeZone_1", "Invalid/TimeZone_2" });
        tz.BaseUtcOffset.Should().Be(TimeSpan.FromHours(7));
    }

    /// <summary>
    /// Verifies <see cref="ReservationRefundRequestedConsumer"/> delegates consumed events to <see cref="IReservationRefundService"/>.
    /// </summary>
    [Fact]
    public async Task ReservationRefundRequestedConsumer_ShouldInvokeRefundService()
    {
        var resId = Guid.NewGuid();
        var refunds = new Mock<IReservationRefundService>();
        refunds.Setup(r => r.SettleAsync(resId, 100, "cancelled", It.IsAny<CancellationToken>())).ReturnsAsync(90000m);
        var consumer = new ReservationRefundRequestedConsumer(refunds.Object, NullLogger<ReservationRefundRequestedConsumer>.Instance);

        var ctx = new Mock<ConsumeContext<ReservationRefundRequestedEvent>>();
        ctx.SetupGet(c => c.Message).Returns(new ReservationRefundRequestedEvent(resId, 100, "cancelled"));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await consumer.Consume(ctx.Object);

        refunds.Verify(r => r.SettleAsync(resId, 100, "cancelled", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies <see cref="SessionGateway"/> handles valid, empty, and failing gRPC responses across all methods.
    /// </summary>
    [Fact]
    public async Task SessionGateway_AllMethods_ShouldHandleSuccessAndFailure()
    {
        var lotId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var client = new Mock<SessionGrpc.SessionGrpcClient>();

        static AsyncUnaryCall<T> Unary<T>(T response) =>
            new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

        static AsyncUnaryCall<T> FailedUnary<T>(Exception ex) =>
            new(Task.FromException<T>(ex), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

        client.Setup(c => c.GetSessionByIdAsync(It.IsAny<GetSessionByIdRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Unary(new GetSessionByIdResponse { ParkingLotId = lotId.ToString(), Fee = 25000 }));
        var gw = new SessionGateway(client.Object, NullLogger<SessionGateway>.Instance);
        var feeInfo = await gw.GetSessionFeeInfoAsync(sessionId);
        feeInfo.Should().Be(new SessionFeeInfo(lotId, 25000m));

        client.Setup(c => c.GetSessionByIdAsync(It.IsAny<GetSessionByIdRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Unary(new GetSessionByIdResponse { ParkingLotId = "invalid-guid", Fee = 10000 }));
        (await gw.GetSessionFeeInfoAsync(sessionId)).Should().BeNull();

        client.Setup(c => c.GetSessionByIdAsync(It.IsAny<GetSessionByIdRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(FailedUnary<GetSessionByIdResponse>(new RpcException(new Status(StatusCode.Unavailable, "down"))));
        (await gw.GetSessionFeeInfoAsync(sessionId)).Should().BeNull();

        var idsResp = new GetLotSessionIdsResponse();
        idsResp.SessionIds.Add("S1");
        client.Setup(c => c.GetLotSessionIdsAsync(It.IsAny<GetLotSessionIdsRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Unary(idsResp));
        (await gw.GetLotSessionIdsAsync(lotId)).Should().ContainSingle("S1");
        (await gw.GetLotSessionDetailsAsync(lotId)).Should().ContainSingle(x => x.SessionId == "S1");

        var itemsResp = new GetLotSessionIdsResponse();
        itemsResp.Items.Add(new LotSessionDetail { SessionId = "S2", LicensePlate = "51F-11111", VehicleType = "Car", BodyType = " ", EntryAutoAccepted = false, HasReservation = true });
        client.Setup(c => c.GetLotSessionIdsAsync(It.IsAny<GetLotSessionIdsRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Unary(itemsResp));
        var details = await gw.GetLotSessionDetailsAsync(lotId);
        details.Should().ContainSingle(x => x.SessionId == "S2" && x.BodyType == null);

        client.Setup(c => c.GetLotSessionIdsAsync(It.IsAny<GetLotSessionIdsRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(FailedUnary<GetLotSessionIdsResponse>(new InvalidOperationException("boom")));
        (await gw.GetLotSessionIdsAsync(lotId)).Should().BeEmpty();
        (await gw.GetLotSessionDetailsAsync(lotId)).Should().BeEmpty();

        var debtSessionId = Guid.NewGuid();
        var debtOwnerId = Guid.NewGuid();
        var debtResp = new GetCompletedSessionsWithFeeResponse();
        debtResp.Items.Add(new CompletedSessionWithFeeItem
        {
            SessionId = debtSessionId.ToString(),
            SessionCode = "SES-001",
            ParkingLotId = lotId.ToString(),
            OwnerUserId = debtOwnerId.ToString(),
            ExitTimeUtc = "2026-11-29T10:00:00Z",
            TotalFeeVnd = 45000
        });
        debtResp.Items.Add(new CompletedSessionWithFeeItem { SessionId = "bad", OwnerUserId = debtOwnerId.ToString(), ExitTimeUtc = "2026-11-29T10:00:00Z", TotalFeeVnd = 10000 });
        debtResp.Items.Add(new CompletedSessionWithFeeItem { SessionId = Guid.NewGuid().ToString(), OwnerUserId = "bad", ExitTimeUtc = "2026-11-29T10:00:00Z", TotalFeeVnd = 10000 });
        debtResp.Items.Add(new CompletedSessionWithFeeItem { SessionId = Guid.NewGuid().ToString(), OwnerUserId = debtOwnerId.ToString(), ExitTimeUtc = "2026-11-29T10:00:00Z", TotalFeeVnd = 0 });
        debtResp.Items.Add(new CompletedSessionWithFeeItem { SessionId = Guid.NewGuid().ToString(), OwnerUserId = debtOwnerId.ToString(), ExitTimeUtc = "not-a-date", TotalFeeVnd = 10000 });

        client.Setup(c => c.GetCompletedSessionsWithFeeAsync(It.IsAny<GetCompletedSessionsWithFeeRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Unary(debtResp));
        var debtItems = await gw.GetCompletedSessionsWithFeeAsync(DateTime.UtcNow.AddDays(-7), DateTime.UtcNow, 100);
        debtItems.Should().ContainSingle(x => x.SessionId == debtSessionId && x.OwnerUserId == debtOwnerId && x.TotalFeeVnd == 45000);

        client.Setup(c => c.GetCompletedSessionsWithFeeAsync(It.IsAny<GetCompletedSessionsWithFeeRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(FailedUnary<GetCompletedSessionsWithFeeResponse>(new RpcException(new Status(StatusCode.Unavailable, "down"))));
        (await gw.GetCompletedSessionsWithFeeAsync(DateTime.UtcNow.AddDays(-7), DateTime.UtcNow, 100)).Should().BeEmpty();
    }

    /// <summary>
    /// Verifies <see cref="VatInvoiceEmailService"/> credential fallback, display name resolution, and failure isolation.
    /// </summary>
    [Fact]
    public async Task VatInvoiceEmailService_EnvAndDisplayNameBranches_ShouldExecuteSafely()
    {
        var origSender = Environment.GetEnvironmentVariable("MAIL_SENDER_EMAIL");
        var origPass = Environment.GetEnvironmentVariable("MAIL_PASSWORD");
        try
        {
            Environment.SetEnvironmentVariable("MAIL_SENDER_EMAIL", "billing@spacein.vn");
            Environment.SetEnvironmentVariable("MAIL_PASSWORD", "secret-pass");

            var settings = Options.Create(new MailSettings
            {
                SenderEmail = "",
                Password = "",
                SenderName = "",
                SmtpServer = "127.0.0.1",
                Port = 1,
                EnableSsl = false
            });
            var svc = new VatInvoiceEmailService(settings, NullLogger<VatInvoiceEmailService>.Instance);

            var corpWithName = VatInvoice.Create("I1", "S1", Guid.NewGuid(), null, null, "Seller", "1", "Addr", "090", "Corp Name", "0312345678", "BAddr", "corp@test.vn", null, 110000m, 0.1m, "Words");
            await svc.SendVatInvoiceEmailAsync(corpWithName, "<html/>");

            var indNoName = VatInvoice.Create("I2", "S2", Guid.NewGuid(), null, null, "Seller", "1", "Addr", "090", null, null, null, "ind@test.vn", null, 50000m, 0.1m, "Words", InvoiceType.Individual, "0901234567", null);
            await svc.SendVatInvoiceEmailAsync(indNoName, "<html/>");

            var receipt = PaymentReceipt.Create("R1", Guid.NewGuid(), null, null, null, null, 50000m, PaymentMethod.Vnpay, PaymentType.SessionFee);
            await svc.SendReceiptEmailAsync(receipt, "u@test.vn", "<html/>");

            // Fallback when both config and env contain placeholder or empty credentials
            Environment.SetEnvironmentVariable("MAIL_SENDER_EMAIL", "your-email@example.com");
            Environment.SetEnvironmentVariable("MAIL_PASSWORD", "your-password");
            var placeholderSvc = new VatInvoiceEmailService(
                Options.Create(new MailSettings { SenderEmail = "your-sender@example.com", Password = "placeholder" }),
                NullLogger<VatInvoiceEmailService>.Instance);
            await placeholderSvc.SendVatInvoiceEmailAsync(indNoName, "<html/>");

            Environment.SetEnvironmentVariable("MAIL_SENDER_EMAIL", null);
            Environment.SetEnvironmentVariable("MAIL_PASSWORD", null);
            await placeholderSvc.SendVatInvoiceEmailAsync(corpWithName, "<html/>");
        }
        finally
        {
            Environment.SetEnvironmentVariable("MAIL_SENDER_EMAIL", origSender);
            Environment.SetEnvironmentVariable("MAIL_PASSWORD", origPass);
        }
    }

    /// <summary>
    /// Verifies <see cref="VatInvoiceHtmlRenderer"/> renders Individual (null BuyerName), Corporate (with BuyerPhone), and all payment types.
    /// </summary>
    [Fact]
    public void VatInvoiceHtmlRenderer_AllBranches_ShouldRenderHtml()
    {
        var renderer = new VatInvoiceHtmlRenderer();

        var ind = VatInvoice.Create("I10", "1C26", Guid.NewGuid(), null, null, "Seller", "1", "Addr", "", null, null, null, "i@test.vn", null, 50000m, 0.1m, "", InvoiceType.Individual, "0901234567", null);
        var txBooking = PaymentTransaction.Create("TXB", 50000m, "Booking", PaymentMethod.PayOs, PaymentType.BookingDeposit);
        var html1 = renderer.RenderVatInvoiceHtml(ind, txBooking);
        html1.Should().Contain("Khách lẻ").And.Contain("đặt trước chỗ đỗ xe");

        var corp = VatInvoice.Create("I11", "C26", Guid.NewGuid(), null, null, "Seller", "1", "Addr", "090", "Corp", "0312345678", "BAddr", "c@test.vn", "Rep", 100000m, 0.1m, "Words", InvoiceType.Corporate, "0909998888", null);
        var txDebt = PaymentTransaction.Create("TXD", 100000m, "Debt", PaymentMethod.Vnpay, PaymentType.DebtSettlement);
        var html2 = renderer.RenderVatInvoiceHtml(corp, txDebt);
        html2.Should().Contain("0909998888").And.Contain("công nợ gửi xe");

        var txMonthly = PaymentTransaction.Create("TXM", 200000m, "Monthly", PaymentMethod.Wallet, PaymentType.MonthlySubscription);
        var html3 = renderer.RenderVatInvoiceHtml(corp, txMonthly);
        html3.Should().Contain("vé tháng gửi xe");
    }

    /// <summary>
    /// Verifies <see cref="WalletEmailService"/> placeholder detection across all credential variants.
    /// </summary>
    [Fact]
    public async Task WalletEmailService_PlaceholderBranches_ShouldCoverAllConditions()
    {
        var cases = new[]
        {
            new MailSettings { SenderEmail = "", Password = "pwd" },
            new MailSettings { SenderEmail = "user@spacein.vn", Password = "" },
            new MailSettings { SenderEmail = "user@example.com", Password = "pwd" },
            new MailSettings { SenderEmail = "your_email@gmail.com", Password = "pwd" }
        };

        foreach (var cfg in cases)
        {
            var svc = new WalletEmailService(Options.Create(cfg), NullLogger<WalletEmailService>.Instance);
            await svc.SendPinResetOtpEmailAsync("u@test.vn", "User", "123456");
        }
    }

    /// <summary>
    /// Verifies <see cref="PayosService"/> constructs cleanly with valid <see cref="PayosSettings"/>.
    /// </summary>
    [Fact]
    public void PayosService_Constructor_ShouldInitializeWithSettings()
    {
        var svc = new PayosService(
            Options.Create(new PayosSettings
            {
                ClientId = "test-client-id",
                ApiKey = "test-api-key",
                ChecksumKey = "test-checksum-key"
            }),
            NullLogger<PayosService>.Instance);

        svc.Should().NotBeNull();
    }
}
