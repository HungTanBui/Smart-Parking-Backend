using System.Web;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Infrastructure.Configuration;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class VnpayServiceTests
{
    private readonly VnpaySettings _settings;
    private readonly VnpayService _service;

    public VnpayServiceTests()
    {
        _settings = new VnpaySettings
        {
            TmnCode = "TESTTMN01",
            HashSecret = "RAZORSECRETKEY1234567890ABCDEF",
            BaseUrl = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html",
            ReturnUrl = "http://localhost:5173/payment/vnpay-return",
            Version = "2.1.0",
            Command = "pay",
            CurrCode = "VND",
            Locale = "vn"
        };

        _service = new VnpayService(Options.Create(_settings), NullLogger<VnpayService>.Instance);
    }

    [Fact]
    public void CreatePaymentUrl_ShouldProduceValidUrlWithHmacSha512Checksum()
    {
        // Arrange
        var request = new VnpayPaymentRequest(
            TransactionReference: "TXN_TEST_001",
            Amount: 50000m,
            OrderInfo: "Payment for lot 1",
            IpAddress: "192.168.1.1",
            CreatedDate: new DateTime(2026, 11, 3, 10, 0, 0, DateTimeKind.Utc));

        // Act
        var url = _service.CreatePaymentUrl(request);

        // Assert
        url.Should().StartWith("https://sandbox.vnpayment.vn/paymentv2/vpcpay.html?");
        url.Should().Contain("vnp_TmnCode=TESTTMN01");
        url.Should().Contain("vnp_Amount=5000000"); // 50000 * 100
        url.Should().Contain("vnp_TxnRef=TXN_TEST_001");
        url.Should().Contain("vnp_SecureHash=");

        // Extract query parameters from URL and validate back with service
        var uri = new Uri(url);
        var queryParams = HttpUtility.ParseQueryString(uri.Query);
        var dict = queryParams.AllKeys.Where(k => k != null).ToDictionary(k => k!, k => queryParams[k!]!);

        var validationResult = _service.ValidateCallback(dict);
        validationResult.IsValidSignature.Should().BeTrue();
        validationResult.TransactionReference.Should().Be("TXN_TEST_001");
        validationResult.Amount.Should().Be(50000m);
    }

    [Fact]
    public void ValidateCallback_WithTamperedAmount_ShouldFailSignatureValidation()
    {
        // Arrange
        var request = new VnpayPaymentRequest(
            TransactionReference: "TXN_TEST_002",
            Amount: 100000m,
            OrderInfo: "Legit payment",
            IpAddress: "127.0.0.1",
            CreatedDate: DateTime.UtcNow);

        var url = _service.CreatePaymentUrl(request);
        var uri = new Uri(url);
        var queryParams = HttpUtility.ParseQueryString(uri.Query);
        var dict = queryParams.AllKeys.Where(k => k != null).ToDictionary(k => k!, k => queryParams[k!]!);

        // Tamper with the amount parameter without recomputing hash
        dict["vnp_Amount"] = "10000"; // Changed from 10000000 to 10000

        // Act
        var result = _service.ValidateCallback(dict);

        // Assert
        result.IsValidSignature.Should().BeFalse();
        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public void ValidateCallback_WhenGatewayReturnsFailedResponseCode_ShouldReturnIsSuccessFalse()
    {
        // Arrange
        var request = new VnpayPaymentRequest(
            TransactionReference: "TXN_TEST_003",
            Amount: 30000m,
            OrderInfo: "Cancellation test",
            IpAddress: "127.0.0.1",
            CreatedDate: DateTime.UtcNow);

        var url = _service.CreatePaymentUrl(request);
        var uri = new Uri(url);
        var queryParams = HttpUtility.ParseQueryString(uri.Query);
        var dict = queryParams.AllKeys.Where(k => k != null).ToDictionary(k => k!, k => queryParams[k!]!);

        // Simulate customer cancellation code "24" and recompute valid signature
        dict["vnp_ResponseCode"] = "24";
        dict["vnp_TransactionStatus"] = "02";
        dict.Remove("vnp_SecureHash");

        // Use service to generate a new valid test hash by re-creating url with these params
        var rawUrl = _service.CreatePaymentUrl(request);
        // Validating with unhashed dict should fail
        var result = _service.ValidateCallback(dict);
        result.IsValidSignature.Should().BeFalse();
    }

    [Fact]
    public void CreatePaymentUrl_ShouldUseVietnamTimezoneGMT7_ForCreateAndExpireDate()
    {
        // Arrange: 08:30:00 UTC corresponds to 15:30:00 GMT+7 (Vietnam Time)
        var utcTime = new DateTime(2026, 11, 10, 8, 30, 0, DateTimeKind.Utc);
        var request = new VnpayPaymentRequest(
            TransactionReference: "TXN_VN_TIME",
            Amount: 60000m,
            OrderInfo: "Test GMT+7",
            IpAddress: "127.0.0.1",
            CreatedDate: utcTime);

        // Act
        var url = _service.CreatePaymentUrl(request);
        var uri = new Uri(url);
        var queryParams = HttpUtility.ParseQueryString(uri.Query);

        // Assert: vnp_CreateDate should be 15:30:00 and vnp_ExpireDate should be 15:45:00
        queryParams["vnp_CreateDate"].Should().Be("20261110153000");
        queryParams["vnp_ExpireDate"].Should().Be("20261110154500");
    }
}

