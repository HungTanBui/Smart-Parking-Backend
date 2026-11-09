using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Application.Common.Models;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Shifts;

public record FaceInfoData(Guid Id, string Status, DateTime CreatedAt, DateTime? ReviewedAt, string? RejectReason, bool HasApprovedTemplate);

public record ManagerFaceData(Guid Id, Guid StaffUserId, string? StaffName, string Status, List<string> Photos);

public record FacePoseData(bool FaceFound, string? Issue, double? Yaw, bool Frontal, int ImageWidth, int ImageHeight);

/// <summary>
/// Face enrollment: the staff member enrolls (consent, Vision builds the template, stored encrypted, pending), the
/// lot manager approves / rejects; withdrawing consent revokes and deletes the template. Vision is faked
/// (<see cref="FakeVisionFaceClient"/>); the AES-GCM protector is the real one with a test key.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class FaceEnrollmentApiTests : ParkingApiTestBase, IDisposable
{
    private const string StaffFaceUrl = "/api/v1/staff/face";
    private static readonly string[] Frames = ["data:image/jpeg;base64,AAAA", "data:image/jpeg;base64,BBBB",
        "data:image/jpeg;base64,CCCC", "data:image/jpeg;base64,DDDD", "data:image/jpeg;base64,EEEE"];

    public FaceEnrollmentApiTests(ParkingApiFactory factory) : base(factory) { }

    public void Dispose() => Factory.VisionFace.Reset();

    private static string ReviewUrl(Guid lotId) => $"{ManagerBase}/{lotId}/face-enrollments";

    private async Task<(TestUser Manager, Guid LotId, TestUser Staff)> StaffOnLotAsync()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewUser("Staff");
        Factory.StaffDirectory.Add(staff.UserId, $"Nhân viên {Tag()}");
        await Factory.WithDbAsync(db =>
        {
            db.StaffAssignments.Add(StaffAssignment.Create(staff.UserId, lot.Id, manager.UserId));
            return db.SaveChangesAsync();
        });
        return (manager, lot.Id, staff);
    }

    private Task<ApiResult<FaceInfoData>> EnrollAsync(TestUser staff, bool consent = true) =>
        PostAsync<FaceInfoData>(StaffFaceUrl, new { images = Frames, challenge = "turnLeft", consent }, staff);

    [Fact]
    public async Task Enroll_StoresAnEncryptedTemplate_PendingApproval()
    {
        var (_, _, staff) = await StaffOnLotAsync();

        var result = await EnrollAsync(staff);

        result.Status.Should().Be(HttpStatusCode.Created, result.Body);
        result.Data!.Status.Should().Be("PendingApproval");
        result.Data.HasApprovedTemplate.Should().BeFalse();
        Factory.VisionFace.Calls.Should().ContainSingle(c => c.Method == "enroll" && c.ImageCount == 5 && c.Challenge == "turnLeft");

        var saved = await Factory.WithDbAsync(db => db.FaceEnrollments.SingleAsync(x => x.StaffUserId == staff.UserId));
        saved.EncryptedTemplate.Should().StartWith("v1.").And.NotContain(FakeVisionFaceClient.Template);
        saved.EncryptedPhotos.Should().StartWith("v1.").And.NotContain("AAAA");
        result.Body.Should().NotContain(FakeVisionFaceClient.Template);
    }

    [Fact]
    public async Task Enroll_WithoutConsent_Is400()
    {
        var (_, _, staff) = await StaffOnLotAsync();

        var result = await EnrollAsync(staff, consent: false);

        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.ErrorCode.Should().Be("FACE_CONSENT_REQUIRED");
        Factory.VisionFace.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Enroll_WhenTheFramesCannotBeUsed_ReturnsTheVisionReason()
    {
        var (_, _, staff) = await StaffOnLotAsync();
        Factory.VisionFace.EnrollAnswer = new(null, 0, "LIVENESS_FAILED", "Chưa xác nhận được người thật.");

        var result = await EnrollAsync(staff);

        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.ErrorCode.Should().Be("LIVENESS_FAILED");
        result.Message.Should().Be("Chưa xác nhận được người thật.");
        (await Factory.WithDbAsync(db => db.FaceEnrollments.CountAsync(x => x.StaffUserId == staff.UserId))).Should().Be(0);
    }

    [Fact]
    public async Task Enroll_StaffNotOnAnyLot_Is400()
    {
        var staff = NewUser("Staff");

        var result = await EnrollAsync(staff);

        result.Status.Should().Be(HttpStatusCode.BadRequest);
        result.ErrorCode.Should().Be("STAFF_NOT_ON_LOT");
    }

    [Fact]
    public async Task Enroll_VisionDown_Is500WithFaceServiceUnavailable()
    {
        var (_, _, staff) = await StaffOnLotAsync();
        Factory.VisionFace.Down = true;

        var result = await EnrollAsync(staff);

        result.Status.Should().Be(HttpStatusCode.InternalServerError);
        result.ErrorCode.Should().Be("FACE_SERVICE_UNAVAILABLE");
    }

    [Fact]
    public async Task Enroll_OneFrame_Is400Validation()
    {
        var (_, _, staff) = await StaffOnLotAsync();

        var result = await PostAsync<FaceInfoData>(StaffFaceUrl, new { images = Frames.Take(1), consent = true }, staff);

        result.Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Manager_SeesThePhoto_ApprovesIt_PhotoIsDeleted_AndOldTemplateIsReplaced()
    {
        var (manager, lotId, staff) = await StaffOnLotAsync();
        (await EnrollAsync(staff)).Status.Should().Be(HttpStatusCode.Created);

        var pending = await GetAsync<PagedResult<ManagerFaceData>>(ReviewUrl(lotId), manager);
        pending.Status.Should().Be(HttpStatusCode.OK, pending.Body);
        var row = pending.Data!.Items.Should().ContainSingle(x => x.StaffUserId == staff.UserId).Which;
        row.Photos.Should().Equal(Frames[0]);
        row.StaffName.Should().StartWith("Nhân viên");

        var approved = await PostAsync<object>($"{ReviewUrl(lotId)}/{row.Id}/approve", new { }, manager);
        approved.Status.Should().Be(HttpStatusCode.OK, approved.Body);
        (await GetAsync<FaceInfoData>(StaffFaceUrl, staff)).Data!.Should()
            .Match<FaceInfoData>(x => x.Status == "Approved" && x.HasApprovedTemplate);

        // Re-enroll: the old template stays in use until the new one is approved, then it is revoked.
        (await EnrollAsync(staff)).Data!.HasApprovedTemplate.Should().BeTrue();
        var second = (await GetAsync<PagedResult<ManagerFaceData>>(ReviewUrl(lotId), manager)).Data!.Items.Single(x => x.StaffUserId == staff.UserId);
        (await PostAsync<object>($"{ReviewUrl(lotId)}/{second.Id}/approve", new { }, manager)).Status.Should().Be(HttpStatusCode.OK);

        var rows = await Factory.WithDbAsync(db => db.FaceEnrollments.Where(x => x.StaffUserId == staff.UserId).ToListAsync());
        rows.Should().ContainSingle(x => x.Status == FaceEnrollmentStatus.Approved).Which.Id.Should().Be(second.Id);
        rows.Should().OnlyContain(x => x.EncryptedPhotos == null);
        rows.Single(x => x.Id == row.Id).Should().Match<FaceEnrollment>(x => x.Status == FaceEnrollmentStatus.Revoked && x.EncryptedTemplate == null);
    }

    [Fact]
    public async Task Manager_Reject_NeedsAReason_AndCannotReviewTwice()
    {
        var (manager, lotId, staff) = await StaffOnLotAsync();
        await EnrollAsync(staff);
        var id = (await GetAsync<PagedResult<ManagerFaceData>>(ReviewUrl(lotId), manager)).Data!.Items.Single(x => x.StaffUserId == staff.UserId).Id;

        (await PostAsync<object>($"{ReviewUrl(lotId)}/{id}/reject", new { reason = "" }, manager)).Status
            .Should().Be(HttpStatusCode.BadRequest);
        var rejected = await PostAsync<object>($"{ReviewUrl(lotId)}/{id}/reject", new { reason = "Ảnh không phải bạn" }, manager);
        rejected.Status.Should().Be(HttpStatusCode.OK, rejected.Body);

        var again = await PostAsync<object>($"{ReviewUrl(lotId)}/{id}/approve", new { }, manager);
        again.Status.Should().Be(HttpStatusCode.BadRequest);
        again.ErrorCode.Should().Be("FACE_ENROLLMENT_ALREADY_REVIEWED");
        (await GetAsync<FaceInfoData>(StaffFaceUrl, staff)).Data!.RejectReason.Should().Be("Ảnh không phải bạn");
    }

    [Fact]
    public async Task Manager_OfAnotherLot_CannotSeeOrApprove()
    {
        var (_, lotId, staff) = await StaffOnLotAsync();
        await EnrollAsync(staff);
        var other = NewManager();
        var otherLot = await CreateOkAsync(other);
        var id = await Factory.WithDbAsync(db => db.FaceEnrollments.Where(x => x.StaffUserId == staff.UserId).Select(x => x.Id).SingleAsync());

        (await GetAsync<object>(ReviewUrl(lotId), other)).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<PagedResult<ManagerFaceData>>(ReviewUrl(otherLot.Id), other)).Data!.Items.Should().BeEmpty();
        var approve = await PostAsync<object>($"{ReviewUrl(otherLot.Id)}/{id}/approve", new { }, other);
        approve.Status.Should().Be(HttpStatusCode.NotFound);
        approve.ErrorCode.Should().Be("FACE_ENROLLMENT_NOT_FOUND");
    }

    [Fact]
    public async Task Withdraw_RevokesAndDeletesTheTemplates()
    {
        var (manager, lotId, staff) = await StaffOnLotAsync();
        await EnrollAsync(staff);
        var id = (await GetAsync<PagedResult<ManagerFaceData>>(ReviewUrl(lotId), manager)).Data!.Items.Single(x => x.StaffUserId == staff.UserId).Id;
        await PostAsync<object>($"{ReviewUrl(lotId)}/{id}/approve", new { }, manager);
        await EnrollAsync(staff);

        var result = await DeleteAsync<object>(StaffFaceUrl, staff);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var rows = await Factory.WithDbAsync(db => db.FaceEnrollments.Where(x => x.StaffUserId == staff.UserId).ToListAsync());
        rows.Should().HaveCount(2).And.OnlyContain(x => x.Status == FaceEnrollmentStatus.Revoked && x.EncryptedTemplate == null);
    }

    [Fact]
    public async Task PoseCheck_PassesTheVisionAnswerThrough()
    {
        var staff = NewUser("Staff");

        var result = await PostAsync<FacePoseData>($"{StaffFaceUrl}/check", new { image = Frames[0] }, staff);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data.Should().Be(new FacePoseData(true, null, 0.02, true, 480, 360));
        result.Body.Should().Contain("\"box\":{");
    }

    [Fact]
    public async Task FaceEndpoints_AreForStaffOnly()
    {
        var manager = NewManager();

        (await GetAsync<object>(StaffFaceUrl, manager)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync<object>(StaffFaceUrl)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }
}
