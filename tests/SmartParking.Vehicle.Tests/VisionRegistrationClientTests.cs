using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Infrastructure.Services;

namespace SmartParking.Vehicle.Tests;

public class VisionRegistrationClientTests
{
    private const string Success = """{"success":true,"data":{"plate":"71F-000.76","brand":"Hyundai","modelCode":"SOLATI","color":"Silver","fields":{"plate":{"needsReview":false},"brand":{"needsReview":false},"modelCode":{"needsReview":true},"color":{"needsReview":false}}}}""";
    private static VisionRegistrationClient Create(StubHandler handler, string url = "http://vision:5005") =>
        new(new HttpClient(handler), Options.Create(new VisionServiceOptions { BaseUrl = url, ApiKey = "secret" }), NullLogger<VisionRegistrationClient>.Instance);
    private static HttpResponseMessage Response(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body) };

    [Fact]
    public async Task SendsImageAndMapsValuesAndReview()
    {
        string? path = null, key = null, payload = null;
        var handler = new StubHandler(async request =>
        {
            path = request.RequestUri!.AbsolutePath;
            key = request.Headers.GetValues("X-Api-Key").Single();
            payload = await request.Content!.ReadAsStringAsync();
            return Response(HttpStatusCode.OK, Success);
        });
        var result = await Create(handler).ExtractCertificateAsync([1, 2, 3], "private.jpg");
        result.Should().NotBeNull();
        result!.LicensePlate.Should().Be("71F-000.76");
        result.VehicleBrand.Should().Be("Hyundai");
        result.VehicleModel.Should().Be("SOLATI");
        result.VehicleColor.Should().Be("Silver");
        result.NeedsReview.Should().Equal("vehicleModel");
        path.Should().Be("/api/v1/registrations/read");
        key.Should().Be("secret");
        using var json = JsonDocument.Parse(payload!);
        json.RootElement.EnumerateObject().Should().ContainSingle();
        json.RootElement.GetProperty("image").GetString().Should().Be("AQID");
    }

    [Fact]
    public async Task NullFieldsNeedReview()
    {
        var body = """{"success":true,"data":{"plate":null,"brand":null,"modelCode":null,"color":"Silver","fields":{"plate":{"needsReview":true},"brand":{"needsReview":true},"modelCode":{"needsReview":true},"color":{"needsReview":false}}}}""";
        var result = await Create(new StubHandler(_ => Task.FromResult(Response(HttpStatusCode.OK, body)))).ExtractCertificateAsync([1], "x");
        result!.LicensePlate.Should().BeNull();
        result.VehicleBrand.Should().BeNull();
        result.VehicleModel.Should().BeNull();
        result.NeedsReview.Should().Equal("licensePlate", "vehicleBrand", "vehicleModel");
    }

    /// <summary>Exact body returned by the vision-service for a real card whose plate is blurred.</summary>
    [Fact]
    public async Task ReadsTheRealVisionResponse()
    {
        const string body = """{"success": true, "message": "Đọc giấy đăng ký xe thành công.", "errorCode": null, "data": {"plate": null, "brand": "Isuzu", "modelCode": "QKR77HE4", "color": "Trắng", "fields": {"plate": {"confidence": 0.0, "needsReview": true}, "brand": {"confidence": 0.96, "needsReview": false}, "modelCode": {"confidence": 0.975, "needsReview": true}, "color": {"confidence": 0.783, "needsReview": true}}}, "timestamp": "2026-11-05T13:38:38.878611Z"}""";

        var result = await Create(new StubHandler(_ => Task.FromResult(Response(HttpStatusCode.OK, body)))).ExtractCertificateAsync([1], "x");

        result.Should().Be(result! with { LicensePlate = null, VehicleBrand = "Isuzu", VehicleModel = "QKR77HE4", VehicleColor = "Trắng" });
        result.NeedsReview.Should().Equal("licensePlate", "vehicleModel", "vehicleColor");
    }

    [Theory]
    [InlineData("INVALID_IMAGE")]
    [InlineData("REGISTRATION_UNREADABLE")]
    public async Task KnownBadRequestReturnsNull(string code)
    {
        var body = $$"""{"success":false,"errorCode":"{{code}}","data":null}""";
        var result = await Create(new StubHandler(_ => Task.FromResult(Response(HttpStatusCode.BadRequest, body)))).ExtractCertificateAsync([1], "x");
        result.Should().BeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "broken")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"data":{"plate":"71F-000.76"}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"data":{"fields":{"plate":{"needsReview":false},"brand":{"needsReview":false},"modelCode":{"needsReview":false}}}}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"success":false,"errorCode":"SOMETHING_ELSE"}""")]
    public async Task BadResponsesAreUnavailable(HttpStatusCode status, string body)
    {
        var client = Create(new StubHandler(_ => Task.FromResult(Response(status, body))));
        await client.Invoking(c => c.ExtractCertificateAsync([1], "x")).Should().ThrowAsync<OcrServiceUnavailableException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NetworkAndTimeoutAreUnavailable(bool timeout)
    {
        Exception failure = timeout ? new TaskCanceledException() : new HttpRequestException();
        var client = Create(new StubHandler(_ => throw failure));
        await client.Invoking(c => c.ExtractCertificateAsync([1], "x")).Should().ThrowAsync<OcrServiceUnavailableException>();
    }

    [Fact]
    public async Task EmptyBaseUrlIsUnavailable()
    {
        var client = Create(new StubHandler(_ => throw new InvalidOperationException()), "");
        await client.Invoking(c => c.ExtractCertificateAsync([1], "x")).Should().ThrowAsync<OcrServiceUnavailableException>();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }
}
