using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Session.Tests.Infrastructure;

/// <summary>
/// Unit tests for <see cref="SessionPaymentGrpcGateway"/> and <see cref="SessionPaymentRecordResult"/>.
/// </summary>
public class SessionPaymentGrpcGatewayTests
{
    private static AsyncUnaryCall<RecordSessionCashPaymentResponse> UnarySuccess(RecordSessionCashPaymentResponse response) =>
        new(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });

    /// <summary>
    /// Verifies valid inputs invoke Payment gRPC and return <see cref="SessionPaymentRecordResult.Recorded"/>.
    /// </summary>
    [Fact]
    public async Task RecordSessionCashPaymentSafeAsync_ValidRequest_ReturnsRecorded()
    {
        var mockClient = new Mock<PaymentGrpc.PaymentGrpcClient>();
        mockClient.Setup(c => c.RecordSessionCashPaymentAsync(
                It.IsAny<RecordSessionCashPaymentRequest>(),
                It.IsAny<Metadata?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(UnarySuccess(new RecordSessionCashPaymentResponse { AlreadyRecorded = true }));

        var gateway = new SessionPaymentGrpcGateway(mockClient.Object, NullLogger<SessionPaymentGrpcGateway>.Instance);
        var result = await gateway.RecordSessionCashPaymentSafeAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            25_000,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "51A-123.45",
            DateTime.UtcNow);

        result.Success.Should().BeTrue();
        result.AlreadyRecorded.Should().BeTrue();
        result.IsTransientFailure.Should().BeFalse();
    }

    /// <summary>
    /// Verifies missing identifiers or non-positive amounts return a non-transient failure without calling gRPC.
    /// </summary>
    [Fact]
    public async Task RecordSessionCashPaymentSafeAsync_InvalidArgs_ReturnsNonTransientFailure()
    {
        var mockClient = new Mock<PaymentGrpc.PaymentGrpcClient>();
        var gateway = new SessionPaymentGrpcGateway(mockClient.Object, NullLogger<SessionPaymentGrpcGateway>.Instance);

        var result = await gateway.RecordSessionCashPaymentSafeAsync(
            Guid.Empty,
            Guid.NewGuid(),
            0,
            null,
            null,
            null,
            DateTime.UtcNow);

        result.Success.Should().BeFalse();
        result.IsTransientFailure.Should().BeFalse();
        mockClient.Verify(c => c.RecordSessionCashPaymentAsync(
            It.IsAny<RecordSessionCashPaymentRequest>(),
            It.IsAny<Metadata?>(),
            It.IsAny<DateTime?>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies gRPC <see cref="StatusCode.InvalidArgument"/> maps to non-transient failure while <see cref="StatusCode.Unavailable"/> maps to transient failure.
    /// </summary>
    [Theory]
    [InlineData(StatusCode.InvalidArgument, false)]
    [InlineData(StatusCode.Unavailable, true)]
    public async Task RecordSessionCashPaymentSafeAsync_RpcErrors_MapToExpectedFailure(StatusCode statusCode, bool expectedTransient)
    {
        var mockClient = new Mock<PaymentGrpc.PaymentGrpcClient>();
        mockClient.Setup(c => c.RecordSessionCashPaymentAsync(
                It.IsAny<RecordSessionCashPaymentRequest>(),
                It.IsAny<Metadata?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(statusCode, "error")));

        var gateway = new SessionPaymentGrpcGateway(mockClient.Object, NullLogger<SessionPaymentGrpcGateway>.Instance);
        var result = await gateway.RecordSessionCashPaymentSafeAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            15_000,
            null,
            null,
            null,
            DateTime.UtcNow);

        result.Success.Should().BeFalse();
        result.IsTransientFailure.Should().Be(expectedTransient);
    }
}
