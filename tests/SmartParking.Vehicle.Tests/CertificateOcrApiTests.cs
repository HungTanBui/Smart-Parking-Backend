using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Tests.Infrastructure;

namespace SmartParking.Vehicle.Tests;

public record OcrData(string? LicensePlate, string? VehicleBrand, string? VehicleModel, string? VehicleColor, IReadOnlyList<string> NeedsReview);

[Collection(VehicleApiCollection.Name)]
public class CertificateOcrApiTests : VehicleApiTestBase, IDisposable
{
    public CertificateOcrApiTests(VehicleApiFactory factory) : base(factory) => factory.Ocr.Reset();

    public void Dispose() => Factory.Ocr.Reset();

    [Fact]
    public async Task ReadableReturnsValuesAndSavesOnlyFourFields()
    {
        var user = NewUser();
        Factory.Ocr.Answer = new OcrVehicleResult("71F-000.76", "Hyundai", "SOLATI", "Silver", ["vehicleModel"]);
        var result = await PostFileAsync<OcrData>(OcrUrl, JpegBytes(), "cavet.jpg", "image/jpeg", user);
        result.Status.Should().Be(HttpStatusCode.OK);
        result.Data.Should().BeEquivalentTo(new OcrData("71F-000.76", "Hyundai", "SOLATI", "Silver", ["vehicleModel"]));
        var saved = await Factory.WithDbAsync(db => db.Certificates.SingleAsync(c => c.UserId == user.UserId));
        saved.LicensePlate.Should().Be("71F-000.76");
        saved.VehicleBrand.Should().Be("Hyundai");
        saved.VehicleModel.Should().Be("SOLATI");
        saved.VehicleColor.Should().Be("Silver");
        saved.EngineNumber.Should().BeNull();
        saved.ChassisNumber.Should().BeNull();
        saved.RawOcrData.Should().BeNull();
        saved.ImageUrl.Should().BeNull();
    }

    [Fact]
    public async Task UnreadableReturns400AndSavesNothing()
    {
        var user = NewUser();
        var result = await PostFileAsync<OcrData>(OcrUrl, JpegBytes(), "cavet.jpg", "image/jpeg", user);
        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.ErrorCode.Should().Be(CommonErrorCodes.BadRequest);
        result.Message.Should().Be(VehicleMessages.CertificateUnreadable);
        result.Data.Should().BeNull();
        (await Factory.WithDbAsync(db => db.Certificates.CountAsync(c => c.UserId == user.UserId))).Should().Be(0);
    }

    [Fact]
    public async Task UnavailableReturns500AndSavesNothing()
    {
        var user = NewUser();
        Factory.Ocr.Unavailable = true;
        var result = await PostFileAsync<OcrData>(OcrUrl, JpegBytes(), "cavet.jpg", "image/jpeg", user);
        result.Status.Should().Be(HttpStatusCode.InternalServerError);
        result.ErrorCode.Should().Be("OCR_SERVICE_UNAVAILABLE");
        result.Message.Should().Be(VehicleMessages.OcrServiceUnavailable);
        (await Factory.WithDbAsync(db => db.Certificates.CountAsync(c => c.UserId == user.UserId))).Should().Be(0);
    }

    [Fact]
    public async Task NoFileReturns400()
    {
        var user = NewUser();
        using var request = new HttpRequestMessage(HttpMethod.Post, OcrUrl) { Content = new MultipartFormDataContent() };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.Token);
        using var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task InvalidImageReturns400()
    {
        var result = await PostFileAsync<OcrData>(OcrUrl, Encoding.UTF8.GetBytes("not an image"), "cavet.jpg", "image/jpeg", NewUser());
        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.Message.Should().Be(VehicleMessages.CertificateInvalid);
    }

    [Fact]
    public async Task Over5MbReturns400AndPngIsAccepted()
    {
        var user = NewUser();
        var tooBig = await PostFileAsync<OcrData>(OcrUrl, JpegBytes(5 * 1024 * 1024 + 1), "big.jpg", "image/jpeg", user);
        tooBig.Status.Should().Be(HttpStatusCode.BadRequest);
        tooBig.Message.Should().Be(VehicleMessages.CertificateInvalid);
        Factory.Ocr.Answer = new OcrVehicleResult(null, null, null, "Silver", ["licensePlate", "vehicleBrand", "vehicleModel"]);
        var png = await PostFileAsync<OcrData>(OcrUrl, PngBytes(), "cavet.png", "image/png", user);
        png.Status.Should().Be(HttpStatusCode.OK);
        png.Data!.LicensePlate.Should().BeNull();
    }

    [Fact]
    public async Task NotSignedInReturns401()
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(JpegBytes()), "file", "cavet.jpg" } };
        using var response = await Client.PostAsync(OcrUrl, form);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
