using FluentAssertions;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application;
using SmartParking.Payment.Application.Common.Behaviors;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateDebtPaymentUrl;
using SmartParking.Payment.Application.Features.Payments.Commands.CreatePayosPaymentUrl;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessPayosWebhook;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByReference;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.ResendVatInvoiceEmail;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceByPaymentId;
using SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;
using SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.TransferWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.WithdrawWallet;
using SmartParking.Payment.Application.Features.Wallet.Queries.LookupWalletRecipient;
using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Infrastructure.Services;
using SmartParking.Payment.Tests.UnitTests.TestDoubles;

namespace SmartParking.Payment.Tests.UnitTests.Application;

/// <summary>
/// Regression tests for the Sprint 4 Payment security fixes (C2, C5, H17–H21, M15, M19, N8, N10, N13).
/// </summary>
public class PaymentSecurityRegressionTests
{
    private const string FrontendOrigin = "http://localhost:5173";
    private static readonly IReturnUrlPolicy Policy = new ReturnUrlPolicy(new[] { FrontendOrigin });

    private readonly Mock<IWalletRepository> _walletRepoMock = new();
    private readonly Mock<IPaymentRepository> _paymentRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IPayosService> _payosServiceMock = new();
    private readonly Mock<IPinHasher> _pinHasherMock = new();

    // ---------------------------------------------------------------
    // Validation pipeline is registered (without it no validator runs)
    // ---------------------------------------------------------------
    [Fact]
    public void AddPaymentApplication_ShouldRegisterValidationBehavior()
    {
        var services = new ServiceCollection();

        services.AddPaymentApplication();

        services.Should().Contain(d =>
            d.ServiceType == typeof(IPipelineBehavior<,>) &&
            d.ImplementationType == typeof(ValidationBehavior<,>));
        services.Should().Contain(d => d.ServiceType == typeof(IPaymentCompletionService));
    }

    [Fact]
    public async Task ValidationBehavior_WhenValidatorFails_ShouldThrowBeforeHandler()
    {
        var behavior = new ValidationBehavior<TopupWalletCommand, TopupWalletResponseDto>(
            new IValidator<TopupWalletCommand>[] { new TopupWalletCommandValidator(Policy) });
        var handlerCalled = false;

        var act = () => behavior.Handle(
            new TopupWalletCommand(Guid.NewGuid(), 500000m, "Direct"),
            _ =>
            {
                handlerCalled = true;
                return Task.FromResult<TopupWalletResponseDto>(null!);
            },
            CancellationToken.None);

        await act.Should().ThrowAsync<ValidationException>();
        handlerCalled.Should().BeFalse();
    }

    // ---------------------------------------------------------------
    // C2: Direct top-up is admin only, no default method
    // ---------------------------------------------------------------
    [Theory]
    [InlineData("Direct", false, false)]
    [InlineData("direct", false, false)]
    [InlineData("", false, false)]
    [InlineData("Cash", false, false)]
    [InlineData("Direct", true, true)]
    [InlineData("Vnpay", false, true)]
    [InlineData("Payos", false, true)]
    public void TopupValidator_PaymentMethodRule(string method, bool isAdmin, bool expectedValid)
    {
        var validator = new TopupWalletCommandValidator(Policy);

        var result = validator.Validate(new TopupWalletCommand(Guid.NewGuid(), 50000m, method, IsAdmin: isAdmin));

        result.IsValid.Should().Be(expectedValid);
        if (!expectedValid)
        {
            result.Errors.Should().Contain(e => e.PropertyName == nameof(TopupWalletCommand.PaymentMethod));
        }
    }

    [Fact]
    public void TopupWalletRequest_ShouldNotDefaultToDirect()
    {
        new TopupWalletRequest().PaymentMethod.Should().BeEmpty();
    }

    [Fact]
    public async Task TopupHandler_WhenUserSendsDirect_ShouldRejectWithoutCreditingWallet()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var handler = new TopupWalletCommandHandler(
            _walletRepoMock.Object, _paymentRepoMock.Object, _unitOfWorkMock.Object,
            new Mock<IVnpayService>().Object, _payosServiceMock.Object,
            NullLogger<TopupWalletCommandHandler>.Instance);

        var act = () => handler.Handle(new TopupWalletCommand(userId, 500000m, "Direct"), CancellationToken.None);

        (await act.Should().ThrowAsync<BadRequestException>())
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_TOPUP_METHOD_NOT_ALLOWED);
        wallet.Balance.Should().Be(0m);
        _walletRepoMock.Verify(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---------------------------------------------------------------
    // M19 + N13: whole VND amounts with an upper bound
    // ---------------------------------------------------------------
    [Theory]
    [InlineData(10000.9, false)]
    [InlineData(9999, false)]
    [InlineData(1000000001, false)]
    [InlineData(10000, true)]
    [InlineData(1000000000, true)]
    public void TopupValidator_AmountRule(decimal amount, bool expectedValid)
    {
        var result = new TopupWalletCommandValidator(Policy)
            .Validate(new TopupWalletCommand(Guid.NewGuid(), amount, "Vnpay"));

        result.IsValid.Should().Be(expectedValid);
    }

    [Theory]
    [InlineData(1000, false)]
    [InlineData(4999, false)]
    [InlineData(5000.5, false)]
    [InlineData(1000000001, false)]
    [InlineData(5000, true)]
    public void CreateVnpayUrlValidator_AmountRule(decimal amount, bool expectedValid)
    {
        var result = new CreateVnpayPaymentUrlValidator(Policy)
            .Validate(new CreateVnpayPaymentUrlCommand(amount, "Phi gui xe", UserId: Guid.NewGuid()));

        result.IsValid.Should().Be(expectedValid);
    }

    [Fact]
    public void CreatePayosUrlValidator_WithFractionalAmount_ShouldFail()
    {
        var result = new CreatePayosPaymentUrlValidator(Policy)
            .Validate(new CreatePayosPaymentUrlCommand(10000.5m, "Phi gui xe"));

        result.Errors.Should().Contain(e => e.ErrorMessage == PaymentMessages.AmountMustBeWholeNumber);
    }

    [Fact]
    public void DebtValidator_WithFractionalAmount_ShouldFail()
    {
        var result = new CreateDebtPaymentUrlCommandValidator(Policy).Validate(new CreateDebtPaymentUrlCommand(
            "SES-1", "51A12345", 10000.5m, PaymentMethod.PayOs, UserId: Guid.NewGuid()));

        result.Errors.Should().Contain(e => e.ErrorMessage == PaymentMessages.AmountMustBeWholeNumber);
    }

    [Fact]
    public void TransferValidator_WithFractionalOrHugeAmount_ShouldFail()
    {
        var validator = new TransferWalletCommandValidator();

        validator.Validate(new TransferWalletCommand(Guid.NewGuid(), Guid.NewGuid(), 10000.5m, "123456"))
            .IsValid.Should().BeFalse();
        validator.Validate(new TransferWalletCommand(Guid.NewGuid(), Guid.NewGuid(), 2_000_000_000m, "123456"))
            .IsValid.Should().BeFalse();
    }

    // ---------------------------------------------------------------
    // H18: return/cancel URL whitelist, pay-debt needs a signed-in user
    // ---------------------------------------------------------------
    [Fact]
    public void CreateVnpayUrlValidator_WithForeignReturnUrl_ShouldFail()
    {
        var result = new CreateVnpayPaymentUrlValidator(Policy).Validate(
            new CreateVnpayPaymentUrlCommand(10000m, "Phi gui xe", ReturnUrl: "https://evil.example/cb"));

        result.Errors.Should().Contain(e =>
            e.PropertyName == nameof(CreateVnpayPaymentUrlCommand.ReturnUrl) &&
            e.ErrorMessage == PaymentMessages.ReturnUrlNotAllowed);
    }

    [Fact]
    public void CreateVnpayUrlValidator_WithFrontendReturnUrl_ShouldPass()
    {
        var result = new CreateVnpayPaymentUrlValidator(Policy).Validate(
            new CreateVnpayPaymentUrlCommand(10000m, "Phi gui xe", ReturnUrl: FrontendOrigin + "/payment/vnpay-return?x=1"));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void CreatePayosUrlValidator_WithForeignCancelUrl_ShouldFail()
    {
        var result = new CreatePayosPaymentUrlValidator(Policy).Validate(new CreatePayosPaymentUrlCommand(
            10000m, "Phi gui xe", ReturnUrl: FrontendOrigin + "/ok", CancelUrl: "https://evil.example/cancel"));

        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreatePayosPaymentUrlCommand.CancelUrl));
    }

    [Fact]
    public void TopupValidator_WithForeignReturnUrl_ShouldFail()
    {
        var result = new TopupWalletCommandValidator(Policy).Validate(
            new TopupWalletCommand(Guid.NewGuid(), 50000m, "Payos", ReturnUrl: "http://localhost:5173.evil.example/x"));

        result.Errors.Should().Contain(e => e.PropertyName == nameof(TopupWalletCommand.ReturnUrl));
    }

    [Fact]
    public void DebtValidator_WithoutUserOrWithForeignUrl_ShouldFail()
    {
        var result = new CreateDebtPaymentUrlCommandValidator(Policy).Validate(new CreateDebtPaymentUrlCommand(
            "SES-1", "51A12345", 50000m, PaymentMethod.Vnpay, ReturnUrl: "https://evil.example/cb", UserId: null));

        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateDebtPaymentUrlCommand.UserId));
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateDebtPaymentUrlCommand.ReturnUrl));
    }

    // ---------------------------------------------------------------
    // C5 + N10: owner-only reads, masked bank account number
    // ---------------------------------------------------------------
    [Fact]
    public async Task GetPaymentById_ForAnotherUser_ShouldReturnNull()
    {
        var transaction = PaymentTransaction.Create("TXN_OWNED", 50000m, "Test", userId: Guid.NewGuid());
        _paymentRepoMock.Setup(r => r.GetByIdAsync(transaction.Id, It.IsAny<CancellationToken>())).ReturnsAsync(transaction);
        var handler = new GetPaymentByIdHandler(_paymentRepoMock.Object);

        (await handler.Handle(new GetPaymentByIdQuery(transaction.Id, Guid.NewGuid(), false), CancellationToken.None))
            .Should().BeNull();
        (await handler.Handle(new GetPaymentByIdQuery(transaction.Id, null, false), CancellationToken.None))
            .Should().BeNull();
    }

    [Fact]
    public async Task GetPaymentById_ForAdmin_ShouldReturnDto()
    {
        var transaction = PaymentTransaction.Create("TXN_OWNED", 50000m, "Test", userId: Guid.NewGuid());
        _paymentRepoMock.Setup(r => r.GetByIdAsync(transaction.Id, It.IsAny<CancellationToken>())).ReturnsAsync(transaction);
        var handler = new GetPaymentByIdHandler(_paymentRepoMock.Object);

        var result = await handler.Handle(new GetPaymentByIdQuery(transaction.Id, Guid.NewGuid(), true), CancellationToken.None);

        result.Should().NotBeNull();
    }

    [Fact]
    public async Task GetPaymentByReference_ForAnotherUser_ShouldReturnNull()
    {
        var transaction = PaymentTransaction.Create("TXN_REF_X", 50000m, "Test", userId: Guid.NewGuid());
        _paymentRepoMock.Setup(r => r.GetByReferenceAsync("TXN_REF_X", It.IsAny<CancellationToken>())).ReturnsAsync(transaction);
        var handler = new GetPaymentByReferenceHandler(_paymentRepoMock.Object);

        var result = await handler.Handle(new GetPaymentByReferenceQuery("TXN_REF_X", Guid.NewGuid(), false), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPayosStatus_ForAnotherUser_ShouldReturnNullWithoutSyncing()
    {
        const long orderCode = 2611110001;
        var transaction = PaymentTransaction.Create(orderCode.ToString(), 50000m, "Nap vi",
            PaymentMethod.PayOs, PaymentType.WalletTopup, userId: Guid.NewGuid());
        _paymentRepoMock.Setup(r => r.GetByReferenceAsync(orderCode.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(transaction);
        var handler = CreatePollHandler();

        var result = await handler.Handle(new GetPayosPaymentByOrderCodeQuery(orderCode, Guid.NewGuid(), false), CancellationToken.None);

        result.Should().BeNull();
        _payosServiceMock.Verify(p => p.GetPaymentLinkInformationAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("1", "*")]
    [InlineData("123", "***")]
    [InlineData("12345", "*2345")]
    [InlineData("079099001234", "********1234")]
    [InlineData(" 079099001234 ", "********1234")]
    public void PiiMasker_MaskCitizenId_ShouldHandleNullShortAndFullValues(string? raw, string? expected)
    {
        PiiMasker.MaskCitizenId(raw).Should().Be(expected);
    }

    [Theory]
    [InlineData("079099001234", "********1234")]
    [InlineData(null, null)]
    public void VatInvoiceDto_FromEntity_ShouldMaskCitizenId_WhileEntityRemainsFull(string? rawCitizenId, string? expectedMasked)
    {
        var invoice = VatInvoice.Create(
            "0000001", "1C26TML", Guid.NewGuid(), null, Guid.NewGuid(),
            "Seller", "0318999888", "HCM", "19008888",
            null, null, null, "buyer@example.com", "Nguyen Van A",
            55000m, 0.10m, "Nam muoi lam nghin dong",
            InvoiceType.Individual, buyerPhone: "0901234567", buyerCitizenId: rawCitizenId);

        var dto = VatInvoiceDto.FromEntity(invoice);

        dto.BuyerCitizenId.Should().Be(expectedMasked);
        invoice.BuyerCitizenId.Should().Be(rawCitizenId);
    }

    [Fact]
    public async Task VatInvoice_GetAndResendEndpoints_ShouldReturnMaskedCitizenId_WhileHtmlReceivesFullValue()
    {
        const string rawCitizenId = "079099001234";
        var payment = PaymentTransaction.Create("REF_VAT_MASK", 55000m, "Do xe", PaymentMethod.Vnpay, PaymentType.SessionFee, userId: Guid.NewGuid());
        payment.MarkAsCompleted("VNP_1", "NCB", "1", "ATM", "00", DateTime.UtcNow);
        var invoice = VatInvoice.Create(
            "0000002", "1C26TML", payment.Id, null, payment.UserId,
            "Seller", "0318999888", "HCM", "19008888",
            null, null, null, "buyer@example.com", "Nguyen Van A",
            55000m, 0.10m, "Nam muoi lam nghin dong",
            InvoiceType.Individual, buyerPhone: "0901234567", buyerCitizenId: rawCitizenId);

        var vatRepo = new Mock<IVatInvoiceRepository>();
        vatRepo.Setup(r => r.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);
        _paymentRepoMock.Setup(r => r.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(payment);

        var getHandler = new GetVatInvoiceByPaymentIdHandler(vatRepo.Object);
        var getDto = await getHandler.Handle(new GetVatInvoiceByPaymentIdQuery(payment.Id), CancellationToken.None);
        getDto!.BuyerCitizenId.Should().Be("********1234");

        var htmlRenderer = new Mock<IVatInvoiceHtmlRenderer>();
        htmlRenderer.Setup(r => r.RenderVatInvoiceHtml(It.Is<VatInvoice>(v => v.BuyerCitizenId == rawCitizenId), payment))
            .Returns("<html>Full CCCD</html>");
        var limiter = new Mock<IVatInvoiceResendLimiter>();
        limiter.Setup(l => l.TryAcquire(payment.Id)).Returns((true, 0));
        var resendHandler = new ResendVatInvoiceEmailHandler(
            _paymentRepoMock.Object,
            vatRepo.Object,
            new Mock<IInvoiceAuditLogRepository>().Object,
            htmlRenderer.Object,
            new Mock<IVatInvoiceEmailService>().Object,
            limiter.Object,
            _unitOfWorkMock.Object,
            NullLogger<ResendVatInvoiceEmailHandler>.Instance);

        var resendDto = await resendHandler.Handle(new ResendVatInvoiceEmailCommand(payment.Id), CancellationToken.None);

        resendDto.BuyerCitizenId.Should().Be("********1234");
        htmlRenderer.Verify(r => r.RenderVatInvoiceHtml(It.Is<VatInvoice>(v => v.BuyerCitizenId == rawCitizenId), payment), Times.Once);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("1", "*")]
    [InlineData("12345", "****2345")]
    [InlineData("0123456789012", "****9012")]
    [InlineData(" 0123456789012 ", "****9012")]
    public void PiiMasker_MaskBankAccountNumber_ShouldMaskAllButLastFour(string? raw, string? expected)
    {
        PiiMasker.MaskBankAccountNumber(raw).Should().Be(expected);
    }

    [Fact]
    public void WalletTransactionDto_ForWithdrawal_ShouldMaskBankAccountNumber_WithoutMutatingExistingDescription()
    {
        var walletId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        const string legacyDesc = "Rút tiền về tài khoản ngân hàng VCB (0123456789012 - NGUYEN VAN A)";
        var withdrawTx = WalletTransaction.CreateWithdraw(
            walletId, userId, 100000m, 200000m, "VCB", "0123456789012", "NGUYEN VAN A", legacyDesc, "WD_1");
        var shortAccountTx = WalletTransaction.CreateWithdraw(
            walletId, userId, 50000m, 100000m, "VCB", "1234", "NGUYEN VAN A", "Custom note", "WD_2");
        var topupTx = WalletTransaction.CreateTopup(walletId, userId, 50000m, 0m, "Nap vi", "TOP_1");

        var withdrawDto = WalletTransactionDto.FromEntity(withdrawTx);
        var shortDto = WalletTransactionDto.FromEntity(shortAccountTx);
        var topupDto = WalletTransactionDto.FromEntity(topupTx);

        withdrawDto.BankAccountNumber.Should().Be("****9012");
        withdrawDto.Description.Should().Be(legacyDesc);
        shortDto.BankAccountNumber.Should().Be("****");
        topupDto.BankAccountNumber.Should().BeNull();
    }

    [Theory]
    [InlineData("123456789", "****6789")]
    public async Task WithdrawWalletHandler_ShouldMaskBankAccountNumberInResponseAndNewDescription(
        string rawAccount, string expectedMasked)
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, 500000m);
        wallet.SetPin("pin-hash");
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _pinHasherMock.Setup(h => h.VerifyPin("123456", "pin-hash")).Returns(true);

        WalletTransaction? addedWalletTx = null;
        PaymentTransaction? addedPaymentTx = null;
        _walletRepoMock.Setup(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<WalletTransaction, CancellationToken>((tx, _) => addedWalletTx = tx)
            .Returns(Task.CompletedTask);
        _paymentRepoMock.Setup(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentTransaction, CancellationToken>((tx, _) => addedPaymentTx = tx)
            .Returns(Task.CompletedTask);

        var handler = new WithdrawWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<WithdrawWalletCommandHandler>.Instance);

        var result = await handler.Handle(
            new WithdrawWalletCommand(userId, 100000m, "Vietcombank", rawAccount, "NGUYEN VAN A", "123456"),
            CancellationToken.None);

        result.BankAccountNumber.Should().Be(expectedMasked);
        addedWalletTx.Should().NotBeNull();
        addedWalletTx!.Description.Should().Be($"Rút tiền về tài khoản ngân hàng Vietcombank ({expectedMasked} - NGUYEN VAN A)");
        addedPaymentTx.Should().NotBeNull();
        addedPaymentTx!.OrderInfo.Should().Be(addedWalletTx.Description);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("123456", "******")]
    [InlineData("1234567", "123*567")]
    [InlineData("0912345678", "091****678")]
    [InlineData(" 0987654321 ", "098****321")]
    public void PiiMasker_MaskPhoneNumber_ShouldMaskMiddleDigits(string? raw, string expected)
    {
        PiiMasker.MaskPhoneNumber(raw).Should().Be(expected);
    }

    [Fact]
    public async Task TransferWalletHandler_WhenCounterpartyHasNoFullName_ShouldUseMaskedPhoneInDescriptions()
    {
        var senderId = Guid.NewGuid();
        var receiverId = Guid.NewGuid();
        var senderWallet = Wallet.Create(senderId, 500000m);
        senderWallet.SetPin("pin-hash");
        var receiverWallet = Wallet.Create(receiverId, 0m);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(senderId, It.IsAny<CancellationToken>())).ReturnsAsync(senderWallet);
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(receiverId, It.IsAny<CancellationToken>())).ReturnsAsync(receiverWallet);
        _pinHasherMock.Setup(h => h.VerifyPin("123456", "pin-hash")).Returns(true);

        var contacts = new Mock<IUserContactGateway>();
        contacts.Setup(g => g.GetUserContactAsync(receiverId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(receiverId, "r@example.com", "0987654321", ""));
        contacts.Setup(g => g.GetUserContactAsync(senderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(senderId, "s@example.com", "0912345678", null));

        var addedTransactions = new List<WalletTransaction>();
        _walletRepoMock.Setup(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<WalletTransaction, CancellationToken>((tx, _) => addedTransactions.Add(tx))
            .Returns(Task.CompletedTask);

        var handler = new TransferWalletCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<TransferWalletCommandHandler>.Instance,
            contacts.Object);

        await handler.Handle(new TransferWalletCommand(senderId, receiverId, 50000m, "123456"), CancellationToken.None);

        var outTx = addedTransactions.Single(t => t.TransactionType == WalletTransactionType.TransferOut);
        var inTx = addedTransactions.Single(t => t.TransactionType == WalletTransactionType.TransferIn);
        outTx.Description.Should().Be("Chuyển tiền đến 098****321");
        outTx.Description.Should().NotContain("0987654321");
        inTx.Description.Should().Be("Nhận tiền từ 091****678");
        inTx.Description.Should().NotContain("0912345678");
    }

    [Fact]
    public async Task TransferWalletHandler_WhenReceiverLookupFallsBackToRequestPhone_ShouldMaskPhone()
    {
        var senderId = Guid.NewGuid();
        var receiverId = Guid.NewGuid();
        var senderWallet = Wallet.Create(senderId, 500000m);
        senderWallet.SetPin("pin-hash");
        var receiverWallet = Wallet.Create(receiverId, 0m);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(senderId, It.IsAny<CancellationToken>())).ReturnsAsync(senderWallet);
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(receiverId, It.IsAny<CancellationToken>())).ReturnsAsync(receiverWallet);
        _pinHasherMock.Setup(h => h.VerifyPin("123456", "pin-hash")).Returns(true);

        var contacts = new Mock<IUserContactGateway>();
        contacts.Setup(g => g.GetUserByPhoneAsync("0987654321", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(receiverId, "r@example.com", "0987654321", null));
        contacts.Setup(g => g.GetUserContactAsync(receiverId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Contact service unavailable"));
        contacts.Setup(g => g.GetUserContactAsync(senderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(senderId, "s@example.com", "0912345678", "Nguyen Van Gui"));

        var addedTransactions = new List<WalletTransaction>();
        _walletRepoMock.Setup(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<WalletTransaction, CancellationToken>((tx, _) => addedTransactions.Add(tx))
            .Returns(Task.CompletedTask);

        var handler = new TransferWalletCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<TransferWalletCommandHandler>.Instance,
            contacts.Object);

        await handler.Handle(
            new TransferWalletCommand(senderId, null, 50000m, "123456", ReceiverPhone: "0987654321"),
            CancellationToken.None);

        var outTx = addedTransactions.Single(t => t.TransactionType == WalletTransactionType.TransferOut);
        var inTx = addedTransactions.Single(t => t.TransactionType == WalletTransactionType.TransferIn);
        outTx.Description.Should().Be("Chuyển tiền đến 098****321");
        outTx.Description.Should().NotContain("0987654321");
        inTx.Description.Should().Be("Nhận tiền từ Nguyen Van Gui");
    }

    [Fact]
    public void ForgotWalletPinResponseDto_ShouldNotExposeDevOtp()
    {
        typeof(ForgotWalletPinResponseDto).GetProperty("DevOtp").Should().BeNull();
    }

    // ---------------------------------------------------------------
    // H17: poll and webhook share one idempotent completion
    // ---------------------------------------------------------------
    [Fact]
    public async Task PollPaidThenWebhook_ShouldCreditWalletExactlyOnce()
    {
        var (userId, wallet, transaction, orderCode) = ArrangePendingPayosTopup(100000m);
        SetupPayosPaid(orderCode, 100000);
        SetupWebhook(orderCode, 100000, dataCode: "00");

        await CreatePollHandler().Handle(new GetPayosPaymentByOrderCodeQuery(orderCode, userId, false), CancellationToken.None);
        var webhookResult = await CreateWebhookHandler().Handle(new ProcessPayosWebhookCommand(WebhookPayload("00")), CancellationToken.None);

        transaction.Status.Should().Be(PaymentStatus.Completed);
        wallet.Balance.Should().Be(100000m);
        webhookResult.Success.Should().BeTrue();
        _walletRepoMock.Verify(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WebhookThenPoll_ShouldCreditWalletExactlyOnce()
    {
        var (userId, wallet, transaction, orderCode) = ArrangePendingPayosTopup(100000m);
        SetupPayosPaid(orderCode, 100000);
        SetupWebhook(orderCode, 100000, dataCode: "00");

        await CreateWebhookHandler().Handle(new ProcessPayosWebhookCommand(WebhookPayload("00")), CancellationToken.None);
        var pollResult = await CreatePollHandler().Handle(new GetPayosPaymentByOrderCodeQuery(orderCode, userId, false), CancellationToken.None);

        pollResult!.Status.Should().Be(PaymentStatus.Completed);
        wallet.Balance.Should().Be(100000m);
        _walletRepoMock.Verify(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
        _payosServiceMock.Verify(p => p.GetPaymentLinkInformationAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Poll_WhenPaid_ShouldCreditWalletAndIssueReceipt()
    {
        var (userId, wallet, _, orderCode) = ArrangePendingPayosTopup(70000m);
        SetupPayosPaid(orderCode, 70000);
        var sender = new Mock<ISender>();
        var handler = new GetPayosPaymentByOrderCodeHandler(
            _paymentRepoMock.Object, _unitOfWorkMock.Object, _payosServiceMock.Object,
            CompletionServiceFactory.Create(_paymentRepoMock, _unitOfWorkMock, _walletRepoMock, sender),
            NullLogger<GetPayosPaymentByOrderCodeHandler>.Instance);

        await handler.Handle(new GetPayosPaymentByOrderCodeQuery(orderCode, userId, false), CancellationToken.None);

        wallet.Balance.Should().Be(70000m);
        sender.Verify(s => s.Send(It.IsAny<IRequest<PaymentReceiptDto>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CompletionService_WhenTopupAlreadyCredited_ShouldNotDepositAgain()
    {
        // A second worker may hold a stale Pending copy after the first already credited the wallet.
        var (_, wallet, transaction, _) = ArrangePendingPayosTopup(50000m);
        _walletRepoMock.Setup(r => r.HasTopupForReferenceAsync(wallet.Id, transaction.TransactionReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var service = CompletionServiceFactory.Create(_paymentRepoMock, _unitOfWorkMock, _walletRepoMock);

        var completed = await service.CompleteAsync(transaction, Details(), CancellationToken.None);

        completed.Should().BeTrue();
        transaction.Status.Should().Be(PaymentStatus.Completed);
        wallet.Balance.Should().Be(0m);
        _walletRepoMock.Verify(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CompletionService_WhenAlreadyCompleted_ShouldDoNothing()
    {
        var (_, wallet, transaction, _) = ArrangePendingPayosTopup(50000m);
        transaction.MarkAsCompleted("x", null, null, null, "00", DateTime.UtcNow);
        var service = CompletionServiceFactory.Create(_paymentRepoMock, _unitOfWorkMock, _walletRepoMock);

        var completed = await service.CompleteAsync(transaction, Details(), CancellationToken.None);

        completed.Should().BeFalse();
        wallet.Balance.Should().Be(0m);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---------------------------------------------------------------
    // M15: only the signed data.code decides success
    // ---------------------------------------------------------------
    [Fact]
    public async Task Webhook_WhenOuterCodeIs00ButSignedCodeFails_ShouldMarkFailed()
    {
        var (_, wallet, transaction, orderCode) = ArrangePendingPayosTopup(100000m);
        SetupWebhook(orderCode, 100000, dataCode: "01");

        await CreateWebhookHandler().Handle(new ProcessPayosWebhookCommand(WebhookPayload("00")), CancellationToken.None);

        transaction.Status.Should().Be(PaymentStatus.Failed);
        wallet.Balance.Should().Be(0m);
    }

    // ---------------------------------------------------------------
    // H19: unlocking needs the PIN; PIN lock-outs go through forgot-PIN
    // ---------------------------------------------------------------
    [Fact]
    public async Task Unlock_WithoutPin_ShouldBeRejected()
    {
        var (userId, wallet) = ArrangeLockedWalletWithPin(failedAttempts: 0);

        var act = () => CreateLockHandler().Handle(new ToggleWalletLockCommand(userId, Lock: false), CancellationToken.None);

        (await act.Should().ThrowAsync<BadRequestException>())
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_WALLET_UNLOCK_PIN_REQUIRED);
        wallet.Status.Should().Be(WalletStatus.Locked);
    }

    [Fact]
    public async Task Unlock_WhenLockedByWrongPins_ShouldPointToForgotPinEvenWithCorrectPin()
    {
        var (userId, wallet) = ArrangeLockedWalletWithPin(failedAttempts: 5);
        _pinHasherMock.Setup(h => h.VerifyPin("123456", It.IsAny<string>())).Returns(true);

        var act = () => CreateLockHandler().Handle(new ToggleWalletLockCommand(userId, Lock: false, Pin: "123456"), CancellationToken.None);

        (await act.Should().ThrowAsync<BadRequestException>())
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_WALLET_LOCKED_BY_PIN_ATTEMPTS);
        wallet.Status.Should().Be(WalletStatus.Locked);
    }

    [Fact]
    public async Task Unlock_WithWrongPin_ShouldCountAttempt()
    {
        var (userId, wallet) = ArrangeLockedWalletWithPin(failedAttempts: 1);
        _pinHasherMock.Setup(h => h.VerifyPin(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        var act = () => CreateLockHandler().Handle(new ToggleWalletLockCommand(userId, Lock: false, Pin: "000000"), CancellationToken.None);

        (await act.Should().ThrowAsync<BadRequestException>())
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_INVALID_WALLET_PIN);
        wallet.FailedPinAttempts.Should().Be(2);
        wallet.Status.Should().Be(WalletStatus.Locked);
    }

    [Fact]
    public async Task Unlock_WithCorrectPin_ShouldActivateAndResetCounter()
    {
        var (userId, wallet) = ArrangeLockedWalletWithPin(failedAttempts: 2);
        _pinHasherMock.Setup(h => h.VerifyPin("123456", It.IsAny<string>())).Returns(true);

        var result = await CreateLockHandler().Handle(new ToggleWalletLockCommand(userId, Lock: false, Pin: "123456"), CancellationToken.None);

        result.Status.Should().Be("Active");
        wallet.FailedPinAttempts.Should().Be(0);
    }

    [Fact]
    public async Task ToggleWithoutLockFlag_OnLockedWallet_ShouldAlsoRequirePin()
    {
        var (userId, wallet) = ArrangeLockedWalletWithPin(failedAttempts: 0);

        var act = () => CreateLockHandler().Handle(new ToggleWalletLockCommand(userId), CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>();
        wallet.Status.Should().Be(WalletStatus.Locked);
    }

    [Fact]
    public async Task Lock_ShouldNotRequirePin()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.SetPin("hash");
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        var result = await CreateLockHandler().Handle(new ToggleWalletLockCommand(userId, Lock: true), CancellationToken.None);

        result.Status.Should().Be("Locked");
    }

    // ---------------------------------------------------------------
    // H20: forgot-PIN OTP always goes to the account's own contact
    // ---------------------------------------------------------------
    [Fact]
    public void ForgotWalletPin_ContractsShouldNotAcceptDestination()
    {
        typeof(ForgotWalletPinRequest).GetProperty("Destination").Should().BeNull();
        typeof(ForgotWalletPinCommand).GetProperty("Destination").Should().BeNull();
    }

    [Fact]
    public async Task ForgotWalletPin_ShouldSendToAccountEmailFromIdentity()
    {
        var userId = Guid.NewGuid();
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(Wallet.Create(userId));
        var contacts = new Mock<IUserContactGateway>();
        contacts.Setup(g => g.GetUserContactAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(userId, "owner@example.com", "0912345678", "Chu Vi"));
        var email = new Mock<IWalletEmailService>();
        var handler = new ForgotWalletPinCommandHandler(
            _walletRepoMock.Object, new Mock<IWalletOtpService>().Object, email.Object,
            new Mock<IWalletSmsService>().Object, contacts.Object,
            NullLogger<ForgotWalletPinCommandHandler>.Instance);

        await handler.Handle(new ForgotWalletPinCommand(userId, "Email", UserEmailFromToken: "other@example.com"), CancellationToken.None);

        email.Verify(e => e.SendPinResetOtpEmailAsync("owner@example.com", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        email.Verify(e => e.SendPinResetOtpEmailAsync("other@example.com", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---------------------------------------------------------------
    // H21 + N8: recipient lookup returns masked data only
    // ---------------------------------------------------------------
    [Fact]
    public void WalletRecipientDto_ShouldNotExposePhoneNumber()
    {
        typeof(WalletRecipientDto).GetProperty("PhoneNumber").Should().BeNull();
    }

    [Theory]
    [InlineData("Nguyễn Văn An", "Nguyễn V*** A")]
    [InlineData("Trần Thị Bích Ngọc", "Trần T*** B*** N")]
    [InlineData("Lê An", "Lê A")]
    [InlineData("Minh", "M***")]
    public void MaskFullName_ShouldHideMostOfTheName(string fullName, string expected)
    {
        LookupWalletRecipientHandler.MaskFullName(fullName).Should().Be(expected);
    }

    // ---------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------
    private GetPayosPaymentByOrderCodeHandler CreatePollHandler() => new(
        _paymentRepoMock.Object, _unitOfWorkMock.Object, _payosServiceMock.Object,
        CompletionServiceFactory.Create(_paymentRepoMock, _unitOfWorkMock, _walletRepoMock),
        NullLogger<GetPayosPaymentByOrderCodeHandler>.Instance);

    private ProcessPayosWebhookHandler CreateWebhookHandler() => new(
        _paymentRepoMock.Object, _unitOfWorkMock.Object, _payosServiceMock.Object,
        CompletionServiceFactory.Create(_paymentRepoMock, _unitOfWorkMock, _walletRepoMock),
        NullLogger<ProcessPayosWebhookHandler>.Instance);

    private ToggleWalletLockCommandHandler CreateLockHandler() => new(
        _walletRepoMock.Object, _unitOfWorkMock.Object, _pinHasherMock.Object,
        NullLogger<ToggleWalletLockCommandHandler>.Instance);

    private (Guid UserId, Wallet Wallet, PaymentTransaction Transaction, long OrderCode) ArrangePendingPayosTopup(decimal amount)
    {
        const long orderCode = 2611110099;
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        var transaction = PaymentTransaction.Create(orderCode.ToString(), amount, "Nap vi",
            PaymentMethod.PayOs, PaymentType.WalletTopup, wallet.Id.ToString(), userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _paymentRepoMock.Setup(r => r.GetByReferenceAsync(orderCode.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(transaction);

        // Simulates the database: once a top-up entry is added for this reference, later checks see it.
        var credited = new HashSet<string>();
        _walletRepoMock.Setup(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<WalletTransaction, CancellationToken>((tx, _) => credited.Add(tx.ReferenceId ?? string.Empty))
            .Returns(Task.CompletedTask);
        _walletRepoMock.Setup(r => r.HasTopupForReferenceAsync(wallet.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, string reference, CancellationToken _) => credited.Contains(reference));

        return (userId, wallet, transaction, orderCode);
    }

    private (Guid UserId, Wallet Wallet) ArrangeLockedWalletWithPin(int failedAttempts)
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.SetPin("hash");
        for (var i = 0; i < failedAttempts; i++)
        {
            wallet.RecordFailedPinAttempt();
        }

        wallet.Lock();
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        return (userId, wallet);
    }

    private void SetupPayosPaid(long orderCode, int amount)
    {
        _payosServiceMock.Setup(p => p.GetPaymentLinkInformationAsync(orderCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayosPaymentLinkInfo("pl_1", orderCode, amount, amount, 0, "PAID", null, null, null));
    }

    private void SetupWebhook(long orderCode, int amount, string dataCode)
    {
        _payosServiceMock.Setup(p => p.VerifyWebhookDataAsync(It.IsAny<PayosWebhookPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayosWebhookData(orderCode, amount, "Nap vi", "123", "REF1", null, "VND", "pl_1", dataCode, "desc"));
    }

    private static PayosWebhookPayload WebhookPayload(string outerCode) => new(outerCode, "success", null, "sig");

    private static PaymentCompletionDetails Details() =>
        new("GW1", "VietQR", "REF1", "VietQR", "00", DateTime.UtcNow, "Nạp tiền");
}
