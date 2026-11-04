using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Parking.Application.Features.FaceEnrollment;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Face;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Shifts;

/// <summary>Face template encryption, the Vision HTTP client and the clock-in face verifier (no database).</summary>
public class FaceInfrastructureTests
{
    private static AesGcmFaceTemplateProtector Protector(string? key = ParkingApiFactory.FaceTemplateTestKey) =>
        new(Options.Create(new FaceTemplateOptions { EncryptionKey = key ?? string.Empty }));

    // ── AES-GCM protector ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Protector_RoundTrips_AndUsesAFreshNonce()
    {
        var protector = Protector();

        var a = protector.Protect("sface-2021dec.secret");
        var b = protector.Protect("sface-2021dec.secret");

        a.Should().StartWith("v1.").And.NotBe(b).And.NotContain("secret");
        protector.Unprotect(a).Should().Be("sface-2021dec.secret");
    }

    [Fact]
    public void Protector_RejectsTamperedData_AndAnotherKey()
    {
        var protected1 = Protector().Protect("template");
        var bytes = Convert.FromBase64String(protected1[3..]);
        bytes[^1] ^= 0x01;

        Protector().Unprotect("v1." + Convert.ToBase64String(bytes)).Should().BeNull();
        Protector(Convert.ToBase64String(new byte[32])).Unprotect(protected1).Should().BeNull();
        Protector().Unprotect("not-ours").Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("c2hvcnQ=")]          // 5 bytes, not 32
    [InlineData("%%%")]
    public void Protector_WithoutAValidKey_IsNotConfigured(string? key)
    {
        var protector = Protector(key);

        protector.IsConfigured.Should().BeFalse();
        protector.Unprotect("v1.AAAA").Should().BeNull();
        protector.Invoking(p => p.Protect("x")).Should().Throw<InvalidOperationException>();
    }

    // ── Vision HTTP client ──────────────────────────────────────────────────────────────────────────────────────

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            RequestBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static (VisionFaceClient Client, StubHandler Handler) Client(HttpStatusCode status, string body, string baseUrl = "http://vision:5005")
    {
        var handler = new StubHandler(status, body);
        var options = Options.Create(new VisionFaceOptions { BaseUrl = baseUrl, ApiKey = "k" });
        return (new VisionFaceClient(new HttpClient(handler), options, NullLogger<VisionFaceClient>.Instance), handler);
    }

    [Fact]
    public async Task Client_Enroll_ReadsTheTemplate_AndSendsTheApiKey()
    {
        var (client, handler) = Client(HttpStatusCode.OK,
            """{"success":true,"message":"ok","errorCode":null,"data":{"template":"sface-2021dec.AAAA","imageCount":3}}""");

        var result = await client.EnrollAsync(["a", "b"], "turnLeft", CancellationToken.None);

        result.Should().Be(new VisionFaceEnrollment("sface-2021dec.AAAA", 3, null, "ok"));
        handler.Request!.RequestUri!.ToString().Should().Be("http://vision:5005/api/v1/faces/enroll");
        handler.Request.Headers.GetValues("X-Api-Key").Should().Equal("k");
        handler.RequestBody.Should().Contain("\"challenge\":\"turnLeft\"").And.Contain("\"images\":[\"a\",\"b\"]");
    }

    [Fact]
    public async Task Client_Enroll_400_IsANormalResultWithTheReason()
    {
        var (client, _) = Client(HttpStatusCode.BadRequest,
            """{"success":false,"message":"Ảnh 2: Không thấy khuôn mặt","errorCode":"FACE_NOT_FOUND","data":null}""");

        var result = await client.EnrollAsync(["a", "b"], null, CancellationToken.None);

        result.Should().Be(new VisionFaceEnrollment(null, 0, "FACE_NOT_FOUND", "Ảnh 2: Không thấy khuôn mặt"));
    }

    [Fact]
    public async Task Client_Verify_And_Check_MapTheData()
    {
        var (verify, _) = Client(HttpStatusCode.OK, """{"success":true,"message":"x","errorCode":"LIVENESS_FAILED","data":{"matched":false,"score":0.7,"threshold":0.363,"livenessChecked":true,"livenessPassed":false}}""");
        (await verify.VerifyAsync(["a", "b"], "t", null, CancellationToken.None))
            .Should().Be(new VisionFaceVerification(false, 0.7, true, false, "LIVENESS_FAILED"));

        var (check, _) = Client(HttpStatusCode.OK, """{"success":true,"message":"Tư thế hợp lệ.","errorCode":null,"data":{"faceFound":true,"issue":null,"yaw":-0.2,"frontal":false,"box":{"x":1,"y":2,"width":3,"height":4},"imageWidth":480,"imageHeight":360}}""");
        var pose = await check.CheckAsync("a", CancellationToken.None);
        pose.Should().Be(new VisionFacePose(true, null, -0.2, false, new VisionFaceBox(1, 2, 3, 4), 480, 360, "Tư thế hợp lệ."));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Client_AuthOrServerErrors_MeanUnavailable(HttpStatusCode status)
    {
        var (client, _) = Client(status, "{}");

        await client.Invoking(c => c.CheckAsync("a", CancellationToken.None)).Should().ThrowAsync<FaceServiceUnavailableException>();
    }

    [Fact]
    public async Task Client_WithoutABaseUrl_IsUnavailable()
    {
        var (client, _) = Client(HttpStatusCode.OK, "{}", baseUrl: "");

        await client.Invoking(c => c.EnrollAsync(["a", "b"], null, CancellationToken.None))
            .Should().ThrowAsync<FaceServiceUnavailableException>();
    }

    // ── Clock-in face verifier ──────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true, null, FaceCheck.Matched)]
    [InlineData(false, "LIVENESS_FAILED", FaceCheck.LivenessFailed)]
    [InlineData(false, "FACE_MISMATCH", FaceCheck.Mismatch)]
    [InlineData(false, "FACE_NOT_FOUND", FaceCheck.Mismatch)]
    [InlineData(false, "TEMPLATE_INVALID", FaceCheck.NotEnrolled)]
    public void Verifier_MapsTheVisionAnswer(bool matched, string? errorCode, FaceCheck expected)
    {
        VisionFaceVerifier.Map(new VisionFaceVerification(matched, 0.5, true, matched, errorCode)).Result.Should().Be(expected);
    }

    [Fact]
    public async Task Verifier_DecryptsTheApprovedTemplate_ForVision()
    {
        var protector = Protector();
        var staffId = Guid.NewGuid();
        var enrollment = FaceEnrollment.Create(staffId, protector.Protect("sface-2021dec.REAL"), null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        enrollment.Approve(Guid.NewGuid(), DateTimeOffset.UtcNow);
        var repo = new Mock<IFaceEnrollmentRepository>();
        repo.Setup(r => r.GetLatestApprovedByStaffAsync(staffId, It.IsAny<CancellationToken>())).ReturnsAsync(enrollment);
        var vision = new FakeVisionFaceClient();

        var result = await new VisionFaceVerifier(repo.Object, protector, vision).VerifyAsync(staffId, ["a", "b", "c"], "turnRight");

        result.Should().Be(new FaceVerification(FaceCheck.Matched, 0.8));
        vision.Calls.Should().ContainSingle(c => c.Template == "sface-2021dec.REAL" && c.ImageCount == 3 && c.Challenge == "turnRight");
    }

    [Fact]
    public async Task Verifier_WithoutAnApprovedTemplate_IsNotEnrolled_AndDoesNotCallVision()
    {
        var repo = new Mock<IFaceEnrollmentRepository>();
        var vision = new FakeVisionFaceClient();

        var result = await new VisionFaceVerifier(repo.Object, Protector(), vision).VerifyAsync(Guid.NewGuid(), ["a"], null);

        result.Result.Should().Be(FaceCheck.NotEnrolled);
        vision.Calls.Should().BeEmpty();
    }
}
