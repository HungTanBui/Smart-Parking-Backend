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
using SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;
using SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.TransferWallet;
using SmartParking.Payment.Application.Features.Wallet.Queries.LookupWalletRecipient;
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

    [Fact]
    public void PaymentTransactionDto_ForWithdrawal_ShouldMaskBankAccountNumber()
    {
        var transaction = PaymentTransaction.Create("WD_1", 50000m, "Rut tien", PaymentMethod.Wallet, PaymentType.Other, userId: Guid.NewGuid());
        transaction.MarkAsCompleted("WD_1", "VCB", "0123456789012", PaymentTransactionDto.BankTransferCardType, "00", DateTime.UtcNow);

        var dto = PaymentTransactionDto.FromEntity(transaction);

        dto.BankTranNo.Should().Be("****9012");
    }

    [Fact]
    public void PaymentTransactionDto_ForGatewayPayment_ShouldKeepBankTranNo()
    {
        var transaction = PaymentTransaction.Create("TXN_1", 50000m, "Phi", userId: Guid.NewGuid());
        transaction.MarkAsCompleted("VNP1", "NCB", "VNP14123456", "ATM", "00", DateTime.UtcNow);

        PaymentTransactionDto.FromEntity(transaction).BankTranNo.Should().Be("VNP14123456");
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

        wallet.Lock("Người dùng chủ động tạm khóa ví.");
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
