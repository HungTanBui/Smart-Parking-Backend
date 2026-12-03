using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.ParkingPolicies;

public record PolicyClauseData(string Title, string Body);

public record PolicyData(
    Guid PolicyVersionId,
    Guid? LotId,
    bool IsDefault,
    int VersionNumber,
    string Title,
    List<PolicyClauseData> Clauses,
    DateTime? PublishedAt,
    bool Accepted = false,
    DateTime? AcceptedAt = null,
    DateTime? UpdatedAt = null);

public record ManagerPolicyData(PolicyData? Published, PolicyData? Draft, PolicyData DefaultPolicy);

public record PolicyAcceptanceData(Guid PolicyVersionId, bool Accepted, DateTime AcceptedAt);

/// <summary>
/// Integration tests for the per-lot parking policy: customers read and accept the policy in force at
/// /api/v1/parking-lots/{lotId}/policy, the lot's manager (or an admin) edits and publishes it under
/// /api/v1/manager/parking-lots/{lotId}/policy.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ParkingPolicyApiTests : ParkingApiTestBase
{
    /// <summary>
    /// Creates the test class over the shared API factory.
    /// </summary>
    /// <param name="factory">The shared Parking API factory.</param>
    public ParkingPolicyApiTests(ParkingApiFactory factory) : base(factory) { }

    /// <summary>
    /// Customer policy URL of a lot.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string PolicyUrl(Guid lotId) => $"{Base}/{lotId}/policy";

    /// <summary>
    /// Customer acceptance URL of a lot.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string AcceptUrl(Guid lotId) => $"{Base}/{lotId}/policy/acceptances";

    /// <summary>
    /// Manager policy URL of a lot.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string ManagerPolicyUrl(Guid lotId) => $"{ManagerBase}/{lotId}/policy";

    /// <summary>
    /// Builds a draft body with the given number of clauses.
    /// </summary>
    /// <param name="title">Policy title.</param>
    /// <param name="clauseCount">Number of clauses.</param>
    /// <returns>The request body.</returns>
    private static object DraftBody(string title = "Nội quy bãi thử", int clauseCount = 2) => new
    {
        title,
        clauses = Enumerable.Range(1, clauseCount)
            .Select(i => new { title = $"Điều {i}", body = $"Nội dung **điều {i}**.\nDòng hai." })
            .ToArray()
    };

    /// <summary>
    /// Saves a draft and publishes it as the manager.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="manager">Lot manager (or admin).</param>
    /// <param name="title">Policy title.</param>
    /// <returns>The manager view after publishing.</returns>
    private async Task<ManagerPolicyData> PublishAsync(Guid lotId, TestUser manager, string title = "Nội quy bãi thử")
    {
        var draft = await PutAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lotId)}/draft", DraftBody(title), manager);
        Assert.True(draft.Status == HttpStatusCode.OK, draft.Body);

        var published = await PostAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lotId)}/publish", null, manager);
        Assert.True(published.Status == HttpStatusCode.OK, published.Body);
        return published.Data!;
    }

    /// <summary>
    /// A lot without its own policy returns the seeded SPACEIN default, not yet accepted by a new customer.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task LotWithoutOwnPolicy_GetsSpaceinDefault_NotAcceptedYet()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());
        var customer = NewUser();

        // Act
        var result = await GetAsync<PolicyData>(PolicyUrl(lot.Id), customer);

        // Assert
        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var policy = result.Data!;
        policy.PolicyVersionId.Should().Be(DefaultParkingPolicySeed.Id);
        policy.IsDefault.Should().BeTrue();
        policy.LotId.Should().BeNull();
        policy.VersionNumber.Should().Be(1);
        policy.Title.Should().Be("Quy định bãi đỗ xe & Chính sách SPACEIN");
        policy.Clauses.Should().HaveCount(8);
        policy.Clauses[0].Title.Should().Be("Tốc độ di chuyển & Đèn khẩn cấp");
        policy.Clauses[0].Body.Should().Contain("**dưới 5 km/h**");
        policy.Clauses[5].Title.Should().Be("Chính sách hủy đơn & Hoàn tiền");
        policy.Clauses[5].Body.Should().Contain("hơn 60 phút")
            .And.Contain("15 đến 60 phút")
            .And.Contain("không hoàn tiền (0%)")
            .And.Contain("15 phút")
            .And.Contain("vé tháng");
        policy.Accepted.Should().BeFalse();
        policy.AcceptedAt.Should().BeNull();
        result.Body.Should().MatchRegex("\"publishedAt\":\"[^\"]+Z\"");
        result.Body.Should().Contain("\"acceptedAt\":null");
    }

    /// <summary>
    /// The seeded default row is published and its content hash matches its stored content.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task SeededDefault_HashMatchesItsContent()
    {
        // Act
        var seeded = await Factory.WithDbAsync(db => db.ParkingPolicyVersions.SingleAsync(v => v.Id == DefaultParkingPolicySeed.Id));

        // Assert
        seeded.Status.Should().Be(ParkingPolicyStatus.Published);
        seeded.ParkingLotId.Should().BeNull();
        seeded.ContentHash.Should().HaveLength(64).And.MatchRegex("^[0-9a-f]{64}$");
        seeded.ContentHash.Should().Be(ParkingPolicyVersion.ComputeContentHash(seeded.Title, seeded.ClausesJson));
    }

    /// <summary>
    /// Customer routes answer 401 without a token and 404 PARKING_LOT_NOT_FOUND for an unknown lot.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task CustomerRoutes_NeedSignIn_AndAnExistingLot()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());

        // Act
        var anonymous = await GetAsync<PolicyData>(PolicyUrl(lot.Id));
        var anonymousAccept = await PostAsync<PolicyAcceptanceData>(AcceptUrl(lot.Id), new { policyVersionId = DefaultParkingPolicySeed.Id }, null);
        var unknown = await GetAsync<PolicyData>(PolicyUrl(Guid.NewGuid()), NewUser());
        var unknownAccept = await PostAsync<PolicyAcceptanceData>(AcceptUrl(Guid.NewGuid()), new { policyVersionId = DefaultParkingPolicySeed.Id }, NewUser());

        // Assert
        anonymous.Status.Should().Be(HttpStatusCode.Unauthorized);
        anonymousAccept.Status.Should().Be(HttpStatusCode.Unauthorized);
        unknown.Status.Should().Be(HttpStatusCode.NotFound, unknown.Body);
        unknown.ErrorCode.Should().Be("PARKING_LOT_NOT_FOUND");
        unknownAccept.Status.Should().Be(HttpStatusCode.NotFound, unknownAccept.Body);
        unknownAccept.ErrorCode.Should().Be("PARKING_LOT_NOT_FOUND");
    }

    /// <summary>
    /// Accepting the same version twice returns 200 both times and keeps the first acceptance time.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Accept_IsIdempotent_KeepsFirstAcceptedAt()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());
        var customer = NewUser();
        var body = new { policyVersionId = DefaultParkingPolicySeed.Id };

        // Act
        var first = await PostAsync<PolicyAcceptanceData>(AcceptUrl(lot.Id), body, customer);
        await Task.Delay(20);
        var second = await PostAsync<PolicyAcceptanceData>(AcceptUrl(lot.Id), body, customer);
        var after = await GetAsync<PolicyData>(PolicyUrl(lot.Id), customer);

        // Assert
        first.Status.Should().Be(HttpStatusCode.OK, first.Body);
        first.Data!.Accepted.Should().BeTrue();
        first.Data.PolicyVersionId.Should().Be(DefaultParkingPolicySeed.Id);
        first.Body.Should().MatchRegex("\"acceptedAt\":\"[^\"]+Z\"");
        second.Status.Should().Be(HttpStatusCode.OK, second.Body);
        second.Data!.AcceptedAt.Should().Be(first.Data.AcceptedAt);
        after.Data!.Accepted.Should().BeTrue();
        after.Data.AcceptedAt.Should().Be(first.Data.AcceptedAt);
        (await Factory.WithDbAsync(db => db.ParkingPolicyAcceptances.CountAsync(a => a.UserId == customer.UserId))).Should().Be(1);
    }

    /// <summary>
    /// Parallel acceptances of the same version all succeed and store a single record.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Accept_InParallel_StoresOneRecord()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());
        var customer = NewUser();
        var body = new { policyVersionId = DefaultParkingPolicySeed.Id };

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync<PolicyAcceptanceData>(AcceptUrl(lot.Id), body, customer)));

        // Assert
        results.Should().OnlyContain(r => r.Status == HttpStatusCode.OK);
        results.Select(r => r.Data!.AcceptedAt).Distinct().Should().HaveCount(1);
        (await Factory.WithDbAsync(db => db.ParkingPolicyAcceptances.CountAsync(a => a.UserId == customer.UserId))).Should().Be(1);
    }

    /// <summary>
    /// Accepting the default policy at one lot counts for every lot that still uses the default.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task DefaultPolicy_AcceptedOnce_CoversEveryLotStillOnTheDefault()
    {
        // Arrange
        var lotA = await CreateOkAsync(NewManager());
        var lotB = await CreateOkAsync(NewManager());
        var customer = NewUser();

        // Act
        (await PostAsync<PolicyAcceptanceData>(AcceptUrl(lotA.Id), new { policyVersionId = DefaultParkingPolicySeed.Id }, customer))
            .Status.Should().Be(HttpStatusCode.OK);
        var atLotB = await GetAsync<PolicyData>(PolicyUrl(lotB.Id), customer);

        // Assert
        atLotB.Data!.IsDefault.Should().BeTrue();
        atLotB.Data.Accepted.Should().BeTrue();
    }

    /// <summary>
    /// Accepting without a version id returns a 400 validation error on policyVersionId.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Accept_MissingVersionId_Returns400Validation()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());

        // Act
        var result = await PostAsync<PolicyAcceptanceData>(AcceptUrl(lot.Id), new { }, NewUser());

        // Assert
        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors.Should().ContainKey("policyVersionId");
    }

    /// <summary>
    /// Accepting a version that is no longer in force returns 400 POLICY_VERSION_OUTDATED.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Accept_VersionNoLongerInForce_Returns400Outdated()
    {
        // Arrange: the customer opened the page while the lot was on the default, then the manager published
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var customer = NewUser();
        var opened = (await GetAsync<PolicyData>(PolicyUrl(lot.Id), customer)).Data!;
        await PublishAsync(lot.Id, manager);

        // Act
        var result = await PostAsync<PolicyAcceptanceData>(AcceptUrl(lot.Id), new { policyVersionId = opened.PolicyVersionId }, customer);
        var random = await PostAsync<PolicyAcceptanceData>(AcceptUrl(lot.Id), new { policyVersionId = Guid.NewGuid() }, customer);

        // Assert
        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be("POLICY_VERSION_OUTDATED");
        result.Message.Should().Be("Chính sách bãi đỗ vừa được cập nhật. Vui lòng đọc lại và đồng ý phiên bản mới.");
        random.Status.Should().Be(HttpStatusCode.BadRequest);
        random.ErrorCode.Should().Be("POLICY_VERSION_OUTDATED");
    }

    /// <summary>
    /// Publishing a new version supersedes the old one and the customer has to accept again.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Publish_NewVersion_CustomerMustAcceptAgain()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var customer = NewUser();

        // Act: version 1 of the lot, accepted
        var v1 = (await PublishAsync(lot.Id, manager, "Nội quy bản 1")).Published!;
        var seenV1 = (await GetAsync<PolicyData>(PolicyUrl(lot.Id), customer)).Data!;
        (await PostAsync<PolicyAcceptanceData>(AcceptUrl(lot.Id), new { policyVersionId = v1.PolicyVersionId }, customer))
            .Status.Should().Be(HttpStatusCode.OK);
        var acceptedV1 = (await GetAsync<PolicyData>(PolicyUrl(lot.Id), customer)).Data!;

        // Act: version 2
        var v2 = (await PublishAsync(lot.Id, manager, "Nội quy bản 2")).Published!;
        var seenV2 = (await GetAsync<PolicyData>(PolicyUrl(lot.Id), customer)).Data!;

        // Assert
        seenV1.IsDefault.Should().BeFalse();
        seenV1.LotId.Should().Be(lot.Id);
        seenV1.VersionNumber.Should().Be(1);
        seenV1.Title.Should().Be("Nội quy bản 1");
        seenV1.Accepted.Should().BeFalse();
        acceptedV1.Accepted.Should().BeTrue();

        v2.VersionNumber.Should().Be(2);
        seenV2.PolicyVersionId.Should().Be(v2.PolicyVersionId);
        seenV2.Title.Should().Be("Nội quy bản 2");
        seenV2.Accepted.Should().BeFalse();
        seenV2.AcceptedAt.Should().BeNull();

        var versions = await Factory.WithDbAsync(db => db.ParkingPolicyVersions.AsNoTracking()
            .Where(v => v.ParkingLotId == lot.Id).OrderBy(v => v.VersionNumber).ToListAsync());
        versions.Select(v => v.Status).Should().Equal(ParkingPolicyStatus.Superseded, ParkingPolicyStatus.Published);
        versions[0].Title.Should().Be("Nội quy bản 1", "a published version is never overwritten");
        versions[1].PublishedBy.Should().Be(manager.UserId);
    }

    /// <summary>
    /// A saved draft is trimmed, shown to the manager and not shown to customers until published.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Draft_IsTrimmed_AndHiddenFromCustomersUntilPublished()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var body = new { title = "  Nội quy nháp  ", clauses = new[] { new { title = " Điều 1 ", body = "  Nội dung.\n\tThụt dòng.  " } } };

        // Act
        var saved = await PutAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lot.Id)}/draft", body, manager);
        var customerView = await GetAsync<PolicyData>(PolicyUrl(lot.Id), NewUser());
        var managerView = await GetAsync<ManagerPolicyData>(ManagerPolicyUrl(lot.Id), manager);

        // Assert
        saved.Status.Should().Be(HttpStatusCode.OK, saved.Body);
        saved.Message.Should().Be("Đã lưu bản nháp chính sách bãi đỗ.");
        var draft = saved.Data!.Draft!;
        draft.Title.Should().Be("Nội quy nháp");
        draft.Clauses.Should().Equal(new PolicyClauseData("Điều 1", "Nội dung.\n\tThụt dòng."));
        draft.PublishedAt.Should().BeNull();
        draft.UpdatedAt.Should().NotBeNull();
        draft.VersionNumber.Should().Be(1);
        saved.Data.Published.Should().BeNull();
        saved.Data.DefaultPolicy.PolicyVersionId.Should().Be(DefaultParkingPolicySeed.Id);
        saved.Body.Should().Contain("\"published\":null");

        customerView.Data!.IsDefault.Should().BeTrue();
        managerView.Status.Should().Be(HttpStatusCode.OK, managerView.Body);
        managerView.Data!.Draft!.PolicyVersionId.Should().Be(draft.PolicyVersionId);
    }

    /// <summary>
    /// Saving a draft twice updates the same row instead of creating a second draft.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task SaveDraft_Twice_UpdatesTheSameDraft()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        // Act
        var first = await PutAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lot.Id)}/draft", DraftBody("Bản A"), manager);
        var second = await PutAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lot.Id)}/draft", DraftBody("Bản B", clauseCount: 3), manager);

        // Assert
        second.Data!.Draft!.PolicyVersionId.Should().Be(first.Data!.Draft!.PolicyVersionId);
        second.Data.Draft.Title.Should().Be("Bản B");
        second.Data.Draft.Clauses.Should().HaveCount(3);
        (await Factory.WithDbAsync(db => db.ParkingPolicyVersions.CountAsync(v => v.ParkingLotId == lot.Id))).Should().Be(1);
    }

    /// <summary>
    /// An invalid clause returns 400 with the camelCase field key of the clause.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task SaveDraft_InvalidClause_Returns400WithFieldKey()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var body = new { title = "Nội quy", clauses = new[] { new { title = "Điều 1", body = new string('a', 2001) } } };

        // Act
        var result = await PutAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lot.Id)}/draft", body, manager);

        // Assert
        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.Errors.Should().ContainKey("clauses[0].body");
        result.Errors!["clauses[0].body"].Should().Contain("Nội dung điều khoản tối đa 2000 ký tự.");
    }

    /// <summary>
    /// Publishing without a draft returns 400 POLICY_DRAFT_NOT_FOUND.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Publish_WithoutDraft_Returns400DraftNotFound()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);

        // Act
        var result = await PostAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lot.Id)}/publish", null, manager);

        // Assert
        result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
        result.ErrorCode.Should().Be("POLICY_DRAFT_NOT_FOUND");
        result.Message.Should().Be("Chưa có bản nháp chính sách để công bố.");
    }

    /// <summary>
    /// A manager of another lot gets 403 on every manager route and changes nothing.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task ManagerOfAnotherLot_Gets403_OnEveryManagerRoute()
    {
        // Arrange
        var owner = NewManager();
        var lot = await CreateOkAsync(owner);
        var stranger = NewManager();
        await CreateOkAsync(stranger);
        var url = ManagerPolicyUrl(lot.Id);

        // Act
        var results = new[]
        {
            await GetAsync<ManagerPolicyData>(url, stranger),
            await PutAsync<ManagerPolicyData>($"{url}/draft", DraftBody(), stranger),
            await PostAsync<ManagerPolicyData>($"{url}/publish", null, stranger),
            await DeleteAsync<ManagerPolicyData>(url, stranger),
            await DeleteAsync<ManagerPolicyData>($"{url}/draft", stranger)
        };

        // Assert
        results.Should().OnlyContain(r => r.Status == HttpStatusCode.Forbidden);
        results.Should().OnlyContain(r => r.ErrorCode == "FORBIDDEN");
        (await Factory.WithDbAsync(db => db.ParkingPolicyVersions.CountAsync(v => v.ParkingLotId == lot.Id))).Should().Be(0);
    }

    /// <summary>
    /// A customer gets 403 on the manager routes.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Customer_Gets403_OnManagerRoutes()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());

        // Act
        var result = await GetAsync<ManagerPolicyData>(ManagerPolicyUrl(lot.Id), NewUser());

        // Assert
        result.Status.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// Manager routes return 404 PARKING_LOT_NOT_FOUND for an unknown lot.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task ManagerRoutes_UnknownLot_Return404()
    {
        // Act
        var result = await GetAsync<ManagerPolicyData>(ManagerPolicyUrl(Guid.NewGuid()), NewAdmin());

        // Assert
        result.Status.Should().Be(HttpStatusCode.NotFound, result.Body);
        result.ErrorCode.Should().Be("PARKING_LOT_NOT_FOUND");
    }

    /// <summary>
    /// An admin can publish the policy of a lot they do not manage.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Admin_ManagesAnyLot()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());
        var admin = NewAdmin();

        // Act
        var view = await PublishAsync(lot.Id, admin, "Nội quy do admin công bố");

        // Assert
        view.Published!.Title.Should().Be("Nội quy do admin công bố");
        view.Published.LotId.Should().Be(lot.Id);
        view.Draft.Should().BeNull();
        (await GetAsync<PolicyData>(PolicyUrl(lot.Id), NewUser())).Data!.Title.Should().Be("Nội quy do admin công bố");
    }

    /// <summary>
    /// Resetting supersedes the lot's own version, the lot uses the default again, and a second reset changes nothing.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Reset_GoesBackToDefault_KeepsOldVersion_AndIsIdempotent()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await PublishAsync(lot.Id, manager);

        // Act
        var reset = await DeleteAsync<ManagerPolicyData>(ManagerPolicyUrl(lot.Id), manager);
        var again = await DeleteAsync<ManagerPolicyData>(ManagerPolicyUrl(lot.Id), manager);
        var customerView = await GetAsync<PolicyData>(PolicyUrl(lot.Id), NewUser());

        // Assert
        reset.Status.Should().Be(HttpStatusCode.OK, reset.Body);
        reset.Message.Should().Be("Bãi đỗ đã chuyển về dùng chính sách SPACEIN mặc định.");
        reset.Data!.Published.Should().BeNull();
        again.Status.Should().Be(HttpStatusCode.OK, again.Body);
        again.Data!.Published.Should().BeNull();
        customerView.Data!.IsDefault.Should().BeTrue();
        customerView.Data.PolicyVersionId.Should().Be(DefaultParkingPolicySeed.Id);

        var statuses = await Factory.WithDbAsync(db => db.ParkingPolicyVersions.Where(v => v.ParkingLotId == lot.Id).Select(v => v.Status).ToListAsync());
        statuses.Should().Equal(ParkingPolicyStatus.Superseded);
    }

    /// <summary>
    /// Publishing after a reset continues the lot's version numbering.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Publish_AfterReset_ContinuesTheVersionSequence()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await PublishAsync(lot.Id, manager);
        (await DeleteAsync<ManagerPolicyData>(ManagerPolicyUrl(lot.Id), manager)).Status.Should().Be(HttpStatusCode.OK);

        // Act
        var view = await PublishAsync(lot.Id, manager, "Nội quy quay lại");

        // Assert
        view.Published!.VersionNumber.Should().Be(2);
    }

    /// <summary>
    /// Discarding removes only the draft and keeps the published version; discarding again is a no-op.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task DiscardDraft_RemovesOnlyTheDraft()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await PublishAsync(lot.Id, manager, "Nội quy đang dùng");
        (await PutAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lot.Id)}/draft", DraftBody("Nháp bỏ đi"), manager))
            .Status.Should().Be(HttpStatusCode.OK);

        // Act
        var discarded = await DeleteAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lot.Id)}/draft", manager);
        var again = await DeleteAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lot.Id)}/draft", manager);

        // Assert
        discarded.Status.Should().Be(HttpStatusCode.OK, discarded.Body);
        discarded.Data!.Draft.Should().BeNull();
        discarded.Data.Published!.Title.Should().Be("Nội quy đang dùng");
        again.Status.Should().Be(HttpStatusCode.OK);
        (await Factory.WithDbAsync(db => db.ParkingPolicyVersions.CountAsync(v => v.ParkingLotId == lot.Id))).Should().Be(1);
    }
}
