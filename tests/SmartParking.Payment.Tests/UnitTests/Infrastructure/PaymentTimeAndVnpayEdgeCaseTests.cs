using System.Reflection;
using System.Web;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Infrastructure.Configuration;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class PaymentTimeAndVnpayEdgeCaseTests
{
    /// <summary>Checks the internal timezone helper crosses year boundaries and treats unspecified values as UTC.</summary>
    /// <param name="kind">The input time kind.</param>
    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    public void ToVietnamTime_YearBoundary_ConvertsToUtcPlusSeven(DateTimeKind kind)
    {
        var method = typeof(VnpayService).Assembly.GetType("SmartParking.Payment.Infrastructure.Common.VietnamTimeZone", true)!.GetMethod("ToVietnamTime", BindingFlags.Public | BindingFlags.Static)!;
        var result = (DateTime)method.Invoke(null, [new DateTime(2026, 12, 31, 20, 30, 0, kind)])!;
        result.Should().Be(new DateTime(2027, 1, 1, 3, 30, 0));
    }

    /// <summary>Checks VNPAY encodes optional overrides, default IP, Vietnam dates and the fifteen-minute expiry.</summary>
    [Fact]
    public void CreatePaymentUrl_OverrideReturnUrl_UsesVietnamDatesAndDefaultIp()
    {
        var service = new VnpayService(Options.Create(new VnpaySettings { TmnCode = "TEST", HashSecret = "test-secret", BaseUrl = "https://example.test/pay", ReturnUrl = "https://example.test/default" }), NullLogger<VnpayService>.Instance);
        var utc = new DateTime(2026, 12, 31, 20, 30, 0, DateTimeKind.Utc);
        var request = new VnpayPaymentRequest("TX", 123.45m, "Parking & test", " ", utc, "https://example.test/return?x=1&y=2");
        var query = HttpUtility.ParseQueryString(new Uri(service.CreatePaymentUrl(request)).Query);
        query["vnp_IpAddr"].Should().Be("127.0.0.1"); query["vnp_Amount"].Should().Be("12345");
        query["vnp_ReturnUrl"].Should().Be(request.ReturnUrl); query["vnp_OrderInfo"].Should().Be("Parking & test");
        query["vnp_CreateDate"].Should().Be("20270101033000"); query["vnp_ExpireDate"].Should().Be("20270101034500");
        var callback = query.AllKeys.Where(k => k != null).ToDictionary(k => k!, k => query[k!]!);
        callback["vnp_SecureHashType"] = "SHA512"; callback["irrelevant"] = "ignored";
        service.ValidateCallback(callback).IsValidSignature.Should().BeTrue();
        callback["vnp_OrderInfo"] = "changed";
        service.ValidateCallback(callback).IsValidSignature.Should().BeFalse();
    }
}
