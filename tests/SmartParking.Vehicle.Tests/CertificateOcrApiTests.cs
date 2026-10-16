using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Tests.Infrastructure;

namespace SmartParking.Vehicle.Tests;

public record OcrData(string LicensePlate, string? VehicleBrand, string? VehicleModel, string? VehicleColor);

/// <summary>POST /api/vehicles/certificate/ocr (placeholder OCR: no real engine, no made-up data).</summary>
[Collection(VehicleApiCollection.Name)]
public class CertificateOcrApiTests : VehicleApiTestBase
{
    public CertificateOcrApiTests(VehicleApiFactory factory) : base(factory) { }

    private Task<int> CertificateCountAsync(Guid userId) =>
        Factory.WithDbAsync(db => db.Certificates.CountAsync(c => c.UserId == userId));

    /// <summary>A JPEG whose bytes embed readable certificate text (stands in for what a real OCR would read).</summary>
    private static byte[] JpegWithText(string text)
    {
        var header = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        return header.Concat(Encoding.UTF8.GetBytes(" " + text + " ")).Concat(new byte[] { 0xFF, 0xD9 }).ToArray();
    }

    [Fact]
    public async Task Readable_Returns200_AndSavesRecord()
    {
        var user = NewUser();

        var result = await PostFileAsync<OcrData>(OcrUrl,
            JpegWithText("BIEN SO: 30G-555.66 NHAN HIEU: Toyota SO LOAI: Vios MAU SON: Bạc"), "cavet.jpg", "image/jpeg", user);

        Assert.Equal(HttpStatusCode.OK, result.Status);
        Assert.Equal("30G-555.66", result.Data!.LicensePlate);
        Assert.Equal("Toyota", result.Data.VehicleBrand);
        Assert.Equal("Vios", result.Data.VehicleModel);
        Assert.Equal("Bạc", result.Data.VehicleColor);
        Assert.Equal(1, await CertificateCountAsync(user.UserId));
    }

    [Fact]
    public async Task Unreadable_Returns422_NoMadeUpData_NoRecordSaved()
    {
        var user = NewUser();

        var result = await PostFileAsync<OcrData>(OcrUrl, JpegBytes(4096), "cavet.jpg", "image/jpeg", user);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, result.Status);
        Assert.Equal(VehicleMessages.CertificateUnreadable, result.Message);
        Assert.Null(result.Data);
        Assert.Equal(0, await CertificateCountAsync(user.UserId));
    }

    [Fact]
    public async Task NotAnImage_Returns400()
    {
        var user = NewUser();

        // Text file named .jpg that even contains a plate: rejected by content (magic bytes)
        var result = await PostFileAsync<OcrData>(OcrUrl, Encoding.UTF8.GetBytes("BIEN SO 30G-555.66"), "cavet.jpg", "image/jpeg", user);

        Assert.Equal(HttpStatusCode.BadRequest, result.Status);
        Assert.Equal(VehicleMessages.CertificateInvalid, result.Message);
        Assert.Equal(0, await CertificateCountAsync(user.UserId));
    }

    [Fact]
    public async Task Over10MB_Returns400_PngAccepted()
    {
        var user = NewUser();

        var tooBig = await PostFileAsync<OcrData>(OcrUrl, JpegBytes(10 * 1024 * 1024 + 1), "big.jpg", "image/jpeg", user);
        Assert.Equal(HttpStatusCode.BadRequest, tooBig.Status);
        Assert.Equal(VehicleMessages.CertificateInvalid, tooBig.Message);

        // A PNG is accepted (then unreadable here -> 422, not 400)
        var png = await PostFileAsync<OcrData>(OcrUrl, PngBytes(), "cavet.png", "image/png", user);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, png.Status);
    }

    [Fact]
    public async Task NotSignedIn_Returns401()
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(JpegBytes()), "file", "cavet.jpg" } };
        using var response = await Client.PostAsync(OcrUrl, form);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
