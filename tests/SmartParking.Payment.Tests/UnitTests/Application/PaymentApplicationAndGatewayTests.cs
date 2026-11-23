using FluentAssertions;
using Grpc.Core;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SmartParking.Payment.Application.Features.InvoiceAudits.Queries.GetInvoiceAuditLogs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CancelReceipt;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;
using SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.ResetWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.SetWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.UpdateWalletSettings;
using SmartParking.Payment.Application.Features.Wallet.Commands.WithdrawWallet;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Infrastructure.BackgroundServices;
using SmartParking.Payment.Infrastructure.Configuration;
using SmartParking.Payment.Infrastructure.Services;
using SmartParking.Shared.Contracts.Events.Payment;
using SmartParking.Shared.Grpc.Booking;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class PaymentApplicationAndGatewayTests
{
    [Fact]
    public void Validators_ShouldValidateCorrectly()
    {
        // 1. WithdrawWalletCommandValidator
        var withdrawValidator = new WithdrawWalletCommandValidator();
        var validWithdraw = new WithdrawWalletCommand(Guid.NewGuid(), 50000m, "VCB", "0123456789", "NGUYEN VAN A", "123456", "note");
        withdrawValidator.Validate(validWithdraw).IsValid.Should().BeTrue();

        var invalidWithdraw = new WithdrawWalletCommand(Guid.Empty, 0m, "", "", "", "12", "note");
        withdrawValidator.Validate(invalidWithdraw).IsValid.Should().BeFalse();

        // 2. UpdateWalletSettingsCommandValidator
        var settingsValidator = new UpdateWalletSettingsCommandValidator();
        var validSettings = new UpdateWalletSettingsCommand(Guid.NewGuid(), 50000m, 1000000m, 5000000m);
        settingsValidator.Validate(validSettings).IsValid.Should().BeTrue();

        var invalidSettings = new UpdateWalletSettingsCommand(Guid.Empty, -1m, -1m, -1m);
        settingsValidator.Validate(invalidSettings).IsValid.Should().BeFalse();

        // 3. SetWalletPinCommandValidator
        var setPinValidator = new SetWalletPinCommandValidator();
        var validSetPin = new SetWalletPinCommand(Guid.NewGuid(), "123456", "123456");
        setPinValidator.Validate(validSetPin).IsValid.Should().BeTrue();

        var invalidSetPin = new SetWalletPinCommand(Guid.Empty, "12345", "654321");
        setPinValidator.Validate(invalidSetPin).IsValid.Should().BeFalse();

        // 4. ResetWalletPinCommandValidator
        var resetPinValidator = new ResetWalletPinCommandValidator();
        var validResetPin = new ResetWalletPinCommand(Guid.NewGuid(), "123456", "654321", "654321");
        resetPinValidator.Validate(validResetPin).IsValid.Should().BeTrue();

        var invalidResetPin = new ResetWalletPinCommand(Guid.Empty, "123", "12345", "999999");
        resetPinValidator.Validate(invalidResetPin).IsValid.Should().BeFalse();

        // 5. PayBookingWithWalletCommandValidator
        var payBookingValidator = new PayBookingWithWalletCommandValidator();
        var validPayBooking = new PayBookingWithWalletCommand(Guid.NewGuid(), Guid.NewGuid(), "123456", "note");
        payBookingValidator.Validate(validPayBooking).IsValid.Should().BeTrue();

        var invalidPayBooking = new PayBookingWithWalletCommand(Guid.Empty, Guid.Empty, "123", "note");
        payBookingValidator.Validate(invalidPayBooking).IsValid.Should().BeFalse();

        // 6. GetInvoiceAuditLogsQueryValidator
        var auditQueryValidator = new GetInvoiceAuditLogsQueryValidator();
        var validAuditQuery = new GetInvoiceAuditLogsQuery(Guid.NewGuid(), null, null, 1, 10);
        auditQueryValidator.Validate(validAuditQuery).IsValid.Should().BeTrue();

        var invalidAuditQuery = new GetInvoiceAuditLogsQuery(null, null, null, 0, 0);
        auditQueryValidator.Validate(invalidAuditQuery).IsValid.Should().BeFalse();

        // 7. CancelReceiptCommandValidator
        var cancelReceiptValidator = new CancelReceiptCommandValidator();
        cancelReceiptValidator.Validate(new CancelReceiptCommand(Guid.NewGuid(), "Reason")).IsValid.Should().BeTrue();
        cancelReceiptValidator.Validate(new CancelReceiptCommand(Guid.Empty, "")).IsValid.Should().BeFalse();

        // 8. CreateReceiptCommandValidator
        var createReceiptValidator = new CreateReceiptCommandValidator();
        createReceiptValidator.Validate(new CreateReceiptCommand(Guid.NewGuid(), "Name", "51H", "Lot", "Note")).IsValid.Should().BeTrue();
        createReceiptValidator.Validate(new CreateReceiptCommand(Guid.Empty, null, null, null, null)).IsValid.Should().BeFalse();

        // 9. CreateVatInvoiceCommandValidator
        var createVatValidator = new CreateVatInvoiceCommandValidator();
        createVatValidator.Validate(new CreateVatInvoiceCommand(Guid.NewGuid(), "Company", "0312345678", "Addr", "user@test.com", "Buyer")).IsValid.Should().BeTrue();
        createVatValidator.Validate(new CreateVatInvoiceCommand(Guid.Empty, "", "", "", "invalid-email", null)).IsValid.Should().BeFalse();
        createVatValidator.Validate(new CreateVatInvoiceCommand(Guid.NewGuid(), BuyerEmail: "retail@test.com", InvoiceType: InvoiceType.Individual, BuyerPhone: "0901234567", BuyerCitizenId: "079099001234")).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task BookingServiceGateway_ShouldHandleGrpcCalls()
    {
        var clientMock = new Mock<BookingGrpc.BookingGrpcClient>();
        var gateway = new BookingServiceGateway(clientMock.Object, NullLogger<BookingServiceGateway>.Instance);

        var bookingId = Guid.NewGuid();

        // 1. GetBookingDetailsAsync - Exists = true
        var getResponse = new GetBookingResponse
        {
            Exists = true,
            ReservationId = bookingId.ToString(),
            ReservationCode = "RES-123",
            UserId = Guid.NewGuid().ToString(),
            ParkingLotId = Guid.NewGuid().ToString(),
            SlotId = Guid.NewGuid().ToString(),
            SlotCode = "A-01",
            PlateNumber = "51F-12345",
            Status = "Pending",
            TotalAmount = 50000,
            IsHoldExpired = false,
            HoldExpiresAt = DateTime.UtcNow.AddMinutes(15).ToString("O")
        };
        clientMock.Setup(c => c.GetBookingByIdAsync(It.IsAny<GetBookingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<GetBookingResponse>(
                Task.FromResult(getResponse), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));

        var details = await gateway.GetBookingDetailsAsync(bookingId);
        details.Should().NotBeNull();
        details!.Code.Should().Be("RES-123");

        // 2. Exists = false
        var notFoundResponse = new GetBookingResponse { Exists = false };
        clientMock.Setup(c => c.GetBookingByIdAsync(It.IsAny<GetBookingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<GetBookingResponse>(
                Task.FromResult(notFoundResponse), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));

        var notFoundDetails = await gateway.GetBookingDetailsAsync(bookingId);
        notFoundDetails.Should().BeNull();

        // 3. Exception branch
        clientMock.Setup(c => c.GetBookingByIdAsync(It.IsAny<GetBookingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "Down")));

        var exDetails = await gateway.GetBookingDetailsAsync(bookingId);
        exDetails.Should().BeNull();

        // 4. ConfirmBookingAsync - Success
        var confirmResponse = new ConfirmBookingResponse { Success = true };
        clientMock.Setup(c => c.ConfirmBookingAsync(It.IsAny<ConfirmBookingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<ConfirmBookingResponse>(
                Task.FromResult(confirmResponse), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));

        var confirmed = await gateway.ConfirmBookingAsync(bookingId, Guid.NewGuid(), 90000);
        confirmed.Should().BeTrue();

        // 5. ConfirmBookingAsync - Exception
        clientMock.Setup(c => c.ConfirmBookingAsync(It.IsAny<ConfirmBookingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Internal, "Error")));

        var failedConfirm = await gateway.ConfirmBookingAsync(bookingId, Guid.NewGuid(), 90000);
        failedConfirm.Should().BeFalse();
    }

    [Fact]
    public async Task UserContactGateway_ShouldHandleIdentityGrpcCalls()
    {
        var clientMock = new Mock<IdentityGrpc.IdentityGrpcClient>();
        var gateway = new UserContactGateway(clientMock.Object, NullLogger<UserContactGateway>.Instance);

        var userId = Guid.NewGuid();

        // 1. GetUserContactAsync - Success
        var userResponse = new GetUserByIdResponse
        {
            UserId = userId.ToString(),
            Email = "user@test.com",
            PhoneNumber = "0901234567",
            FullName = "Nguyen Van A"
        };
        clientMock.Setup(c => c.GetUserByIdAsync(It.IsAny<GetUserByIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<GetUserByIdResponse>(
                Task.FromResult(userResponse), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));

        var contact = await gateway.GetUserContactAsync(userId);
        contact.Should().NotBeNull();
        contact!.Email.Should().Be("user@test.com");

        // 2. NotFound branch
        clientMock.Setup(c => c.GetUserByIdAsync(It.IsAny<GetUserByIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.NotFound, "Not found")));

        var notFoundContact = await gateway.GetUserContactAsync(userId);
        notFoundContact.Should().BeNull();

        // 3. General exception branch
        clientMock.Setup(c => c.GetUserByIdAsync(It.IsAny<GetUserByIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("Fail"));

        var errorContact = await gateway.GetUserContactAsync(userId);
        errorContact.Should().BeNull();

        // 4. GetUserByPhoneAsync - Success
        var phoneResponse = new GetUserByIdResponse
        {
            UserId = userId.ToString(),
            Email = "phone@test.com",
            PhoneNumber = "0901234567",
            FullName = "Nguyen Van B"
        };
        clientMock.Setup(c => c.GetUserByPhoneAsync(It.IsAny<GetUserByPhoneRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<GetUserByIdResponse>(
                Task.FromResult(phoneResponse), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));

        var phoneContact = await gateway.GetUserByPhoneAsync("0901234567");
        phoneContact.Should().NotBeNull();
        phoneContact!.FullName.Should().Be("Nguyen Van B");

        // 5. GetUserByPhoneAsync - Exception
        clientMock.Setup(c => c.GetUserByPhoneAsync(It.IsAny<GetUserByPhoneRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Internal, "Error")));

        var errorPhoneContact = await gateway.GetUserByPhoneAsync("0901234567");
        errorPhoneContact.Should().BeNull();
    }

    [Fact]
    public async Task MassTransitPaymentEventPublisher_ShouldPublish()
    {
        var publishMock = new Mock<IPublishEndpoint>();
        var publisher = new MassTransitPaymentEventPublisher(publishMock.Object);

        var evt = new PaymentSucceededEvent(
            Guid.NewGuid(),
            "TXN_1",
            "ORD_1",
            Guid.NewGuid(),
            50000m,
            "Vnpay",
            "SessionFee",
            DateTime.UtcNow);

        await publisher.PublishPaymentSucceededAsync(evt);
        publishMock.Verify(p => p.Publish(evt, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task EmailAndSmsServices_DevMode_ShouldExecuteWithoutCrash()
    {
        // 1. VatInvoiceEmailService
        var mailSettings = Options.Create(new MailSettings { SenderEmail = "your-gmail@gmail.com", Password = "your-gmail-pass" });
        var vatEmailService = new VatInvoiceEmailService(mailSettings, NullLogger<VatInvoiceEmailService>.Instance);

        var invoice = VatInvoice.Create(
            "INV-01", "C26", Guid.NewGuid(), null, Guid.NewGuid(),
            "SpaceIn", "031234", "HCM", "028", "Client", "03987", "HCM",
            "client@example.com", "Buyer", 50000m, 0.10m, "Words");

        await vatEmailService.SendVatInvoiceEmailAsync(invoice, "<html>Test</html>");

        var indInvoice = VatInvoice.Create(
            "INV-02", "1C26TML", Guid.NewGuid(), null, Guid.NewGuid(),
            "SpaceIn", "031234", "HCM", "028", null, null, null,
            "retail@example.com", "Khach Le", 50000m, 0.10m, "Words",
            InvoiceType.Individual, buyerPhone: "0901234567", buyerCitizenId: "079099001234");

        await vatEmailService.SendVatInvoiceEmailAsync(indInvoice, "<html>Individual</html>");

        // 2. WalletEmailService
        var walletEmailService = new WalletEmailService(mailSettings, NullLogger<WalletEmailService>.Instance);
        await walletEmailService.SendPinResetOtpEmailAsync("user@example.com", "User A", "123456");

        // 3. WalletSmsService
        var walletSmsService = new WalletSmsService(NullLogger<WalletSmsService>.Instance);
        await walletSmsService.SendPinResetOtpSmsAsync("0901234567", "654321");
    }

    [Fact]
    public async Task PaymentExpirationWorker_StartAndStop_ShouldExecuteGracefully()
    {
        var scopeFactoryMock = new Mock<IServiceScopeFactory>();
        var worker = new PaymentExpirationWorker(scopeFactoryMock.Object, NullLogger<PaymentExpirationWorker>.Instance);

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Immediately cancel background loop

        await worker.StartAsync(cts.Token);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ParkingLotGateway_NotifyLotRevenueChangedAsync_ShouldCallGrpcAndSwallowRpcException()
    {
        var clientMock = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        var gateway = new ParkingLotGateway(clientMock.Object, NullLogger<ParkingLotGateway>.Instance);
        var lotId = Guid.NewGuid();

        clientMock
            .Setup(c => c.NotifyLotRevenueChangedAsync(
                It.IsAny<NotifyLotRevenueChangedRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<NotifyLotRevenueChangedResponse>(
                Task.FromResult(new NotifyLotRevenueChangedResponse { Notified = true }),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { }));

        await gateway.NotifyLotRevenueChangedAsync(lotId, "payment_completed");

        clientMock.Verify(c => c.NotifyLotRevenueChangedAsync(
            It.Is<NotifyLotRevenueChangedRequest>(r => r.ParkingLotId == lotId.ToString() && r.Reason == "payment_completed"),
            It.IsAny<Metadata>(),
            It.IsAny<DateTime?>(),
            It.IsAny<CancellationToken>()), Times.Once);

        // Empty lot ID must not invoke gRPC
        await gateway.NotifyLotRevenueChangedAsync(Guid.Empty, "ignored");
        clientMock.Verify(c => c.NotifyLotRevenueChangedAsync(
            It.IsAny<NotifyLotRevenueChangedRequest>(),
            It.IsAny<Metadata>(),
            It.IsAny<DateTime?>(),
            It.IsAny<CancellationToken>()), Times.Once);

        // Transient Parking outage (RpcException) must be swallowed cleanly
        clientMock
            .Setup(c => c.NotifyLotRevenueChangedAsync(
                It.IsAny<NotifyLotRevenueChangedRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "Parking down")));

        var act = () => gateway.NotifyLotRevenueChangedAsync(lotId, "refund");
        await act.Should().NotThrowAsync();
    }
}
