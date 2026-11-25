using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Infrastructure.Configuration;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

/// <summary>
/// Regression tests for VNPAY signature handling (M15, M17) and the return URL whitelist (H18).
/// </summary>
public class PaymentSecurityInfrastructureTests
{
    private static Dictionary<string, string> UnsignedSuccessCallback(string secureHash) => new()
    {
        ["vnp_TxnRef"] = "TXN_1",
        ["vnp_Amount"] = "5000000",
        ["vnp_ResponseCode"] = "00",
        ["vnp_TransactionStatus"] = "00",
        ["vnp_SecureHash"] = secureHash
    };

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateCallback_WhenHashSecretMissing_ShouldRejectEvenEmptySignature(string secret)
    {
        var service = new VnpayService(Options.Create(new VnpaySettings { HashSecret = secret }), NullLogger<VnpayService>.Instance);

        var result = service.ValidateCallback(UnsignedSuccessCallback(string.Empty));

        result.IsValidSignature.Should().BeFalse();
        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public void ValidateCallback_WithEmptySignature_ShouldBeRejected()
    {
        var service = new VnpayService(Options.Create(new VnpaySettings { HashSecret = "SECRET123" }), NullLogger<VnpayService>.Instance);

        service.ValidateCallback(UnsignedSuccessCallback(string.Empty)).IsValidSignature.Should().BeFalse();
    }

    [Fact]
    public void ValidateCallback_WithUppercaseValidSignature_ShouldStillBeAccepted()
    {
        var settings = new VnpaySettings { HashSecret = "SECRET123", TmnCode = "TMN" };
        var service = new VnpayService(Options.Create(settings), NullLogger<VnpayService>.Instance);
        var url = service.CreatePaymentUrl(new VnpayPaymentRequest("TXN_1", 50000m, "Phi", "127.0.0.1", DateTime.UtcNow));
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
        var dict = query.AllKeys.Where(k => k != null).ToDictionary(k => k!, k => query[k!]!);
        dict["vnp_SecureHash"] = dict["vnp_SecureHash"].ToUpperInvariant();

        service.ValidateCallback(dict).IsValidSignature.Should().BeTrue();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("http://localhost:5173/payment/vnpay-return", true)]
    [InlineData("HTTP://LOCALHOST:5173/x?y=1", true)]
    [InlineData("https://evil.example/cb", false)]
    [InlineData("http://localhost:5174/x", false)]
    [InlineData("https://localhost:5173/x", false)]
    [InlineData("http://localhost:5173.evil.example/x", false)]
    [InlineData("http://localhost:5173@evil.example/x", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("/relative/path", false)]
    public void ReturnUrlPolicy_ShouldOnlyAllowConfiguredOrigins(string? url, bool expected)
    {
        var policy = new ReturnUrlPolicy(new[] { "http://localhost:5173" });

        policy.IsAllowed(url).Should().Be(expected);
    }

    [Fact]
    public void ReturnUrlPolicy_ShouldReadArrayFromConfiguration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Payment:AllowedReturnOrigins:0"] = "https://spacein.example",
                ["Payment:AllowedReturnOrigins:1"] = "http://localhost:5173/"
            })
            .Build();

        var policy = new ReturnUrlPolicy(configuration);

        policy.IsAllowed("https://spacein.example/payment").Should().BeTrue();
        policy.IsAllowed("http://localhost:5173/payment").Should().BeTrue();
        policy.IsAllowed("https://other.example/payment").Should().BeFalse();
    }

    [Fact]
    public void ReturnUrlPolicy_WithoutConfiguration_ShouldDefaultToLocalFrontend()
    {
        var policy = new ReturnUrlPolicy(new ConfigurationBuilder().Build());

        policy.IsAllowed("http://localhost:5173/payment").Should().BeTrue();
        policy.IsAllowed("https://evil.example").Should().BeFalse();
    }
}
