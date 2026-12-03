using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Infrastructure;
using SmartParking.Booking.Infrastructure.GrpcClients;
using SmartParking.Booking.Infrastructure.Notifications;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Grpc.Payment;
using SmartParking.Shared.Grpc.Vehicle;

namespace SmartParking.Booking.Tests.Infrastructure;

public class BookingInfrastructureTests
{
    private static AsyncUnaryCall<T> Call<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    private static AsyncUnaryCall<T> FaultedCall<T>(StatusCode code, string detail = "Error") =>
        new(Task.FromException<T>(new RpcException(new Status(code, detail))), Task.FromResult(new Metadata()), () => new Status(code, detail), () => new Metadata(), () => { });

    [Fact]
    public async Task ParkingSlotGateway_GetBookableSlotAsync_ShouldHandleSuccessAndErrors()
    {
        var clientMock = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        var slotId = Guid.NewGuid();
        var lotId = Guid.NewGuid();

        // 1. Success found
        var foundResponse = new GetBookableSlotResponse
        {
            Found = true,
            SlotId = slotId.ToString(),
            SlotCode = "A-01",
            FloorId = Guid.NewGuid().ToString(),
            FloorNumber = 1,
            ZoneId = Guid.NewGuid().ToString(),
            VehicleType = "Car4To7",
            CurrentStatus = "Available",
            ParkingLotId = lotId.ToString(),
            ParkingLotName = "Central Lot",
            IsBookable = true
        };
        clientMock.Setup(c => c.GetBookableSlotAsync(It.IsAny<GetBookableSlotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(foundResponse));

        var gateway = new ParkingSlotGateway(clientMock.Object, NullLogger<ParkingSlotGateway>.Instance);
        var slot = await gateway.GetBookableSlotAsync(slotId, lotId);

        slot.Should().NotBeNull();
        slot!.SlotCode.Should().Be("A-01");

        // 2. Not found in response
        clientMock.Setup(c => c.GetBookableSlotAsync(It.IsAny<GetBookableSlotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(new GetBookableSlotResponse { Found = false }));
        (await gateway.GetBookableSlotAsync(slotId)).Should().BeNull();

        // 3. RpcException NotFound -> returns null
        clientMock.Setup(c => c.GetBookableSlotAsync(It.IsAny<GetBookableSlotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<GetBookableSlotResponse>(StatusCode.NotFound));
        (await gateway.GetBookableSlotAsync(slotId)).Should().BeNull();

        // 4. RpcException Unavailable -> throws ServiceUnavailableException
        clientMock.Setup(c => c.GetBookableSlotAsync(It.IsAny<GetBookableSlotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<GetBookableSlotResponse>(StatusCode.Unavailable));
        var act = async () => await gateway.GetBookableSlotAsync(slotId);
        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }

    /// <summary>
    /// HasAcceptedLotPolicy: passes the user and lot, returns the answer, null for an unknown lot,
    /// and fails closed with ServiceUnavailableException when Parking cannot be reached.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task ParkingSlotGateway_HasAcceptedLotPolicyAsync_ShouldHandleSuccessAndErrors()
    {
        var clientMock = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        HasAcceptedLotPolicyRequest? sent = null;
        var gateway = new ParkingSlotGateway(clientMock.Object, NullLogger<ParkingSlotGateway>.Instance);

        // 1. Accepted / not accepted
        clientMock.Setup(c => c.HasAcceptedLotPolicyAsync(It.IsAny<HasAcceptedLotPolicyRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Callback<HasAcceptedLotPolicyRequest, Metadata, DateTime?, CancellationToken>((r, _, _, _) => sent = r)
                  .Returns(Call(new HasAcceptedLotPolicyResponse { Accepted = true, PolicyVersionId = Guid.NewGuid().ToString() }));
        (await gateway.HasAcceptedLotPolicyAsync(userId, lotId)).Should().BeTrue();
        sent!.UserId.Should().Be(userId.ToString());
        sent.LotId.Should().Be(lotId.ToString());

        clientMock.Setup(c => c.HasAcceptedLotPolicyAsync(It.IsAny<HasAcceptedLotPolicyRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(new HasAcceptedLotPolicyResponse { Accepted = false }));
        (await gateway.HasAcceptedLotPolicyAsync(userId, lotId)).Should().BeFalse();

        // 2. RpcException NotFound -> returns null
        clientMock.Setup(c => c.HasAcceptedLotPolicyAsync(It.IsAny<HasAcceptedLotPolicyRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<HasAcceptedLotPolicyResponse>(StatusCode.NotFound));
        (await gateway.HasAcceptedLotPolicyAsync(userId, lotId)).Should().BeNull();

        // 3. RpcException Unavailable -> throws ServiceUnavailableException
        clientMock.Setup(c => c.HasAcceptedLotPolicyAsync(It.IsAny<HasAcceptedLotPolicyRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<HasAcceptedLotPolicyResponse>(StatusCode.Unavailable));
        var act = async () => await gateway.HasAcceptedLotPolicyAsync(userId, lotId);
        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }

    /// <summary>
    /// Booking:RequirePolicyConsent (env BOOKING_REQUIRE_POLICY_CONSENT) is read at registration;
    /// missing or unreadable values keep it on.
    /// </summary>
    /// <param name="value">Configured value; null leaves the key out.</param>
    /// <param name="expected">Expected switch state.</param>
    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("False", false)]
    [InlineData("not-a-bool", true)]
    public void AddBookingInfrastructure_ReadsRequirePolicyConsent(string? value, bool expected)
    {
        // Booking now refuses to start without the Session gRPC address, so give it one.
        var settings = new Dictionary<string, string?> { ["GrpcServices:SessionUrl"] = "http://localhost:5104" };
        if (value != null)
        {
            settings["Booking:RequirePolicyConsent"] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();

        services.AddBookingInfrastructure(configuration);

        var options = services.Single(d => d.ServiceType == typeof(BookingOptions))
            .ImplementationInstance as BookingOptions;
        options!.RequirePolicyConsent.Should().Be(expected);
    }

    [Fact]
    public async Task ParkingSlotGateway_GetSlotsOfLotAsync_ShouldReturnList()
    {
        var clientMock = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        var lotId = Guid.NewGuid();
        var resp = new GetSlotsOfLotResponse();
        resp.Slots.Add(new SlotInfoItem
        {
            SlotId = Guid.NewGuid().ToString(),
            SlotCode = "A-01",
            FloorId = Guid.NewGuid().ToString(),
            FloorNumber = 1,
            ZoneId = Guid.NewGuid().ToString(),
            ZoneName = "Zone A",
            SlotType = "Car4To7",
            CurrentStatus = "Available",
            IsActive = true
        });

        clientMock.Setup(c => c.GetSlotsOfLotAsync(It.IsAny<GetSlotsOfLotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(resp));

        var gateway = new ParkingSlotGateway(clientMock.Object, NullLogger<ParkingSlotGateway>.Instance);
        var slots = await gateway.GetSlotsOfLotAsync(lotId);
        slots.Should().HaveCount(1);

        // NotFound throws ServiceUnavailableException
        clientMock.Setup(c => c.GetSlotsOfLotAsync(It.IsAny<GetSlotsOfLotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<GetSlotsOfLotResponse>(StatusCode.NotFound));
        var act = async () => await gateway.GetSlotsOfLotAsync(lotId);
        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }

    [Fact]
    public async Task ParkingSlotGateway_HoldSlotAsync_And_ReleaseSlotHoldAsync()
    {
        var clientMock = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        var holdResp = new HoldSlotResponse { Success = true, SlotCode = "A-01" };

        clientMock.Setup(c => c.HoldSlotAsync(It.IsAny<HoldSlotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(holdResp));
        clientMock.Setup(c => c.ReleaseSlotHoldAsync(It.IsAny<ReleaseSlotHoldRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(new ReleaseSlotHoldResponse { Success = true }));

        var gateway = new ParkingSlotGateway(clientMock.Object, NullLogger<ParkingSlotGateway>.Instance);
        var result = await gateway.HoldSlotAsync(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow.AddHours(2), Guid.NewGuid(), "51F-12345");
        result.Success.Should().BeTrue();

        // Release should succeed
        await gateway.ReleaseSlotHoldAsync(Guid.NewGuid(), Guid.NewGuid());

        // Release suppresses NotFound
        clientMock.Setup(c => c.ReleaseSlotHoldAsync(It.IsAny<ReleaseSlotHoldRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<ReleaseSlotHoldResponse>(StatusCode.NotFound));
        await gateway.ReleaseSlotHoldAsync(Guid.NewGuid(), Guid.NewGuid());
    }

    /// <summary>
    /// Verifies that <see cref="ParkingSlotGateway.GetLotPricingAsync"/> reads real lot pricing terms including
    /// monthly fee from Parking gRPC and throws <see cref="ServiceUnavailableException"/> when pricing is missing or unreachable.
    /// </summary>
    [Fact]
    public async Task ParkingSlotGateway_GetLotPricingAsync_ShouldReturnTerms()
    {
        var clientMock = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        var pricingResp = new GetLotPricingResponse
        {
            Found = true,
            FirstBlockMinutes = 90,
            FirstBlockPriceVnd = 30000,
            HourlyPriceVnd = 10000,
            RoundingMinutes = 15,
            ExtendedBlockMinutes = 720,
            ExtendedBlockPriceVnd = 75000,
            OvernightFeeVnd = 50000,
            OvernightStart = "22:00",
            OvernightEnd = "06:00",
            MonthlyFeeVnd = 1850000
        };

        clientMock.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(pricingResp));

        var gateway = new ParkingSlotGateway(clientMock.Object, NullLogger<ParkingSlotGateway>.Instance);
        var terms = await gateway.GetLotPricingAsync(Guid.NewGuid());

        terms.FirstBlockMinutes.Should().Be(90);
        terms.HourlyPrice.Should().Be(10000);
        terms.MonthlyFee.Should().Be(1850000);

        clientMock.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(new GetLotPricingResponse { Found = false }));
        await FluentActions.Invoking(() => gateway.GetLotPricingAsync(Guid.NewGuid()))
            .Should().ThrowAsync<ServiceUnavailableException>();

        clientMock.Setup(c => c.GetLotPricingAsync(It.IsAny<GetLotPricingRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<GetLotPricingResponse>(StatusCode.Unavailable));
        await FluentActions.Invoking(() => gateway.GetLotPricingAsync(Guid.NewGuid()))
            .Should().ThrowAsync<ServiceUnavailableException>();
    }

    [Fact]
    public async Task ParkingSlotGateway_GetLotManagerIdAsync_And_IsStaffOnDutyAsync()
    {
        var clientMock = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        var managerId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();

        clientMock.Setup(c => c.GetParkingLotByIdAsync(It.IsAny<GetParkingLotByIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(new GetParkingLotByIdResponse { ParkingLotId = lotId.ToString(), ManagerUserId = managerId.ToString() }));

        clientMock.Setup(c => c.CheckStaffLotAssignmentAsync(It.IsAny<CheckStaffLotAssignmentRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(new CheckStaffLotAssignmentResponse { IsAssigned = true }));

        var gateway = new ParkingSlotGateway(clientMock.Object, NullLogger<ParkingSlotGateway>.Instance);
        (await gateway.GetLotManagerIdAsync(lotId)).Should().Be(managerId);
        (await gateway.IsStaffOnDutyAsync(staffId, lotId)).Should().BeTrue();

        // Fail-closed on error
        clientMock.Setup(c => c.GetParkingLotByIdAsync(It.IsAny<GetParkingLotByIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<GetParkingLotByIdResponse>(StatusCode.Unavailable));
        clientMock.Setup(c => c.CheckStaffLotAssignmentAsync(It.IsAny<CheckStaffLotAssignmentRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<CheckStaffLotAssignmentResponse>(StatusCode.Unavailable));

        (await gateway.GetLotManagerIdAsync(lotId)).Should().BeNull();
        (await gateway.IsStaffOnDutyAsync(staffId, lotId)).Should().BeFalse();
    }

    [Fact]
    public async Task PaymentStatusGrpcClient_ShouldReturnStatus_AndHandleExceptions()
    {
        var clientMock = new Mock<PaymentGrpc.PaymentGrpcClient>();
        var resId = Guid.NewGuid();
        var resp = new GetPaymentByBookingIdResponse
        {
            Status = "Completed",
            Amount = 50000,
            PaidAt = DateTime.UtcNow.ToString("O")
        };

        clientMock.Setup(c => c.GetPaymentByBookingIdAsync(It.IsAny<GetPaymentByBookingIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(resp));

        var client = new PaymentStatusGrpcClient(clientMock.Object, NullLogger<PaymentStatusGrpcClient>.Instance);
        var status = await client.GetLatestForReservationAsync(resId);

        status.Should().NotBeNull();
        status!.Status.Should().Be("Completed");
        status.Amount.Should().Be(50000);
        status.IsCompleted.Should().BeTrue();

        // NotFound returns null
        clientMock.Setup(c => c.GetPaymentByBookingIdAsync(It.IsAny<GetPaymentByBookingIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<GetPaymentByBookingIdResponse>(StatusCode.NotFound));
        (await client.GetLatestForReservationAsync(resId)).Should().BeNull();

        // Unavailable throws ServiceUnavailableException
        clientMock.Setup(c => c.GetPaymentByBookingIdAsync(It.IsAny<GetPaymentByBookingIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<GetPaymentByBookingIdResponse>(StatusCode.Unavailable));
        var act = async () => await client.GetLatestForReservationAsync(resId);
        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }

    [Fact]
    public async Task PaymentStatusGrpcClient_SettleReservationDepositsAsync_ShouldReturnResultAndReturnNullOnError()
    {
        var clientMock = new Mock<PaymentGrpc.PaymentGrpcClient>();
        var resId = Guid.NewGuid();

        clientMock.Setup(c => c.SettleReservationRefundAsync(It.IsAny<SettleReservationRefundRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(new SettleReservationRefundResponse
                  {
                      RefundedAmount = 80000,
                      WalletRefundedAmount = 80000,
                      CashRefundQueuedAmount = 0,
                      RefundChannel = "Wallet"
                  }));

        var client = new PaymentStatusGrpcClient(clientMock.Object, NullLogger<PaymentStatusGrpcClient>.Instance);
        var settlement = await client.SettleReservationDepositsAsync(resId, 100, "cancel");

        settlement.Should().NotBeNull();
        settlement!.RefundedAmount.Should().Be(80000);
        settlement.WalletRefundedAmount.Should().Be(80000);
        settlement.RefundChannel.Should().Be("Wallet");

        // Unavailable logs warning and returns null (never throws)
        clientMock.Setup(c => c.SettleReservationRefundAsync(It.IsAny<SettleReservationRefundRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<SettleReservationRefundResponse>(StatusCode.Unavailable));

        var failed = await client.SettleReservationDepositsAsync(resId, 100, "cancel");
        failed.Should().BeNull();
    }

    [Fact]
    public async Task NotificationGrpcSender_ShouldDeliverNotification_AndCatchException()
    {
        var clientMock = new Mock<NotificationGrpc.NotificationGrpcClient>();
        clientMock.Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(Call(new SendNotificationResponse { NotificationId = "n1", Created = true }));

        var sender = new NotificationGrpcSender(clientMock.Object, NullLogger<NotificationGrpcSender>.Instance);
        var msg = new NotificationMessage(Guid.NewGuid(), "Booking", "Title", "Body", "/link", "ref1", "dedup1", false);

        // Success
        await sender.SendAsync(msg);
        clientMock.Verify(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Once);

        // Failure caught
        clientMock.Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                  .Returns(FaultedCall<SendNotificationResponse>(StatusCode.Unavailable));
        var act = async () => await sender.SendAsync(msg);
        await act.Should().NotThrowAsync();
    }

    /// <summary>
    /// Verifies <see cref="VehicleOwnershipGrpcClient.GetEngineTypeByPlateAsync"/> normalizes active results,
    /// treats NotFound or inactive vehicles as null, and fails closed on gRPC outages.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task VehicleOwnershipGrpcClient_GetEngineTypeByPlateAsync_ShouldHandleSuccessNotFoundAndUnavailable()
    {
        var clientMock = new Mock<VehicleGrpc.VehicleGrpcClient>();
        var ownershipClient = new VehicleOwnershipGrpcClient(clientMock.Object, NullLogger<VehicleOwnershipGrpcClient>.Instance);

        clientMock.Setup(c => c.GetVehicleByPlateAsync(
                It.IsAny<GetVehicleByPlateRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new GetVehicleByIdResponse { IsActive = true, EngineType = "HYBRID" }));
        (await ownershipClient.GetEngineTypeByPlateAsync("51A-123.45")).Should().Be("hybrid");

        clientMock.Setup(c => c.GetVehicleByPlateAsync(
                It.IsAny<GetVehicleByPlateRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new GetVehicleByIdResponse { IsActive = true, EngineType = "" }));
        (await ownershipClient.GetEngineTypeByPlateAsync("51A-123.45")).Should().Be("gas/oil");

        clientMock.Setup(c => c.GetVehicleByPlateAsync(
                It.IsAny<GetVehicleByPlateRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new GetVehicleByIdResponse { IsActive = false, EngineType = "ev" }));
        (await ownershipClient.GetEngineTypeByPlateAsync("51A-123.45")).Should().BeNull();

        clientMock.Setup(c => c.GetVehicleByPlateAsync(
                It.IsAny<GetVehicleByPlateRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(FaultedCall<GetVehicleByIdResponse>(StatusCode.NotFound));
        (await ownershipClient.GetEngineTypeByPlateAsync("51A-123.45")).Should().BeNull();

        clientMock.Setup(c => c.GetVehicleByPlateAsync(
                It.IsAny<GetVehicleByPlateRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(FaultedCall<GetVehicleByIdResponse>(StatusCode.Unavailable));
        var act = async () => await ownershipClient.GetEngineTypeByPlateAsync("51A-123.45");
        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }
}
