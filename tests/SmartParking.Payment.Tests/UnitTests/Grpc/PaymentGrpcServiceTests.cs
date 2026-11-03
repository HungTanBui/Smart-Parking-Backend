using FluentAssertions;
using Grpc.Core;
using Moq;
using SmartParking.Payment.API.Grpc;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Payment.Tests.UnitTests.Grpc;

public class PaymentGrpcServiceTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly PaymentGrpcService _service;

    public PaymentGrpcServiceTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _service = new PaymentGrpcService(_paymentRepoMock.Object);
    }

    [Fact]
    public async Task GetPaymentByBookingId_WithEmptyBookingId_ShouldThrowRpcException()
    {
        // Arrange
        var request = new GetPaymentByBookingIdRequest { BookingId = "" };
        var context = new TestServerCallContext();

        // Act
        var act = async () => await _service.GetPaymentByBookingId(request, context);

        // Assert
        var ex = await act.Should().ThrowAsync<RpcException>();
        ex.Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task GetPaymentByBookingId_WhenNotFound_ShouldThrowRpcException()
    {
        // Arrange
        var request = new GetPaymentByBookingIdRequest { BookingId = "SESSION_123" };
        var context = new TestServerCallContext();

        _paymentRepoMock.Setup(x => x.GetByOrderReferenceIdAsync("SESSION_123", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);

        // Act
        var act = async () => await _service.GetPaymentByBookingId(request, context);

        // Assert
        var ex = await act.Should().ThrowAsync<RpcException>();
        ex.Which.StatusCode.Should().Be(StatusCode.NotFound);
    }

    [Fact]
    public async Task GetPaymentByBookingId_WhenFound_ShouldReturnProtoResponse()
    {
        // Arrange
        var transaction = PaymentTransaction.Create(
            "TXN_BOOKING_FOUND",
            35000m,
            "Session fee",
            orderReferenceId: "SESSION_456");
        transaction.MarkAsCompleted("VNP999", "NCB", "B123", "ATM", "00", DateTime.UtcNow);

        _paymentRepoMock.Setup(x => x.GetByOrderReferenceIdAsync("SESSION_456", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var request = new GetPaymentByBookingIdRequest { BookingId = "SESSION_456" };
        var context = new TestServerCallContext();

        // Act
        var response = await _service.GetPaymentByBookingId(request, context);

        // Assert
        response.Should().NotBeNull();
        response.PaymentId.Should().Be(transaction.Id.ToString());
        response.BookingId.Should().Be("SESSION_456");
        response.Status.Should().Be("Completed");
        response.Amount.Should().Be(35000.0);
    }

    [Fact]
    public async Task GetPaymentStatus_WhenFound_ShouldReturnProtoResponse()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_STATUS_01", 20000m, "Test");
        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("TXN_STATUS_01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var request = new GetPaymentStatusRequest { PaymentId = "TXN_STATUS_01" };
        var context = new TestServerCallContext();

        // Act
        var response = await _service.GetPaymentStatus(request, context);

        // Assert
        response.Should().NotBeNull();
        response.PaymentId.Should().Be(transaction.Id.ToString());
        response.Status.Should().Be("Pending");
    }
}

/// <summary>
/// Minimal test implementation of ServerCallContext for Payment gRPC tests.
/// </summary>
public class TestServerCallContext : ServerCallContext
{
    private readonly Metadata _requestHeaders = new();
    private readonly CancellationToken _cancellationToken = CancellationToken.None;

    protected override string MethodCore => "TestMethod";
    protected override string HostCore => "localhost";
    protected override string PeerCore => "127.0.0.1";
    protected override DateTime DeadlineCore => DateTime.MaxValue;
    protected override Metadata RequestHeadersCore => _requestHeaders;
    protected override CancellationToken CancellationTokenCore => _cancellationToken;
    protected override Metadata ResponseTrailersCore => new();
    protected override Status StatusCore { get; set; }
    protected override WriteOptions? WriteOptionsCore { get; set; }
    protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());

    protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => null!;
    protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
}

