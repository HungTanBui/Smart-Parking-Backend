using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.ParkingPolicies;

public record PolicyHistoryItemData(
    Guid PolicyVersionId,
    int VersionNumber,
    string Title,
    string Status,
    DateTime PublishedAt,
    DateTime? SupersededAt,
    int ClauseCount,
    int AcceptanceCount);

public record PolicyVersionDetailData(
    Guid PolicyVersionId,
    Guid? LotId,
    bool IsDefault,
    int VersionNumber,
    string Title,
    List<PolicyClauseData> Clauses,
    DateTime? PublishedAt,
    string Status,
    DateTime? SupersededAt,
    int AcceptanceCount,
    string ContentHash);

/// <summary>
/// Integration tests for the policy version history of a lot:
/// GET /api/v1/manager/parking-lots/{lotId}/policy/history and .../policy/versions/{policyVersionId}.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ParkingPolicyHistoryApiTests : ParkingApiTestBase
{
    /// <summary>
    /// Creates the test class over the shared API factory.
    /// </summary>
    /// <param name="factory">The shared Parking API factory.</param>
    public ParkingPolicyHistoryApiTests(ParkingApiFactory factory) : base(factory) { }

    /// <summary>
    /// Manager policy URL of a lot.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string ManagerPolicyUrl(Guid lotId) => $"{ManagerBase}/{lotId}/policy";

    /// <summary>
    /// History URL of a lot.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string HistoryUrl(Guid lotId) => $"{ManagerPolicyUrl(lotId)}/history";

    /// <summary>
    /// Version detail URL of a lot.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="policyVersionId">Version id.</param>
    /// <returns>The URL.</returns>
    private static string VersionUrl(Guid lotId, Guid policyVersionId) => $"{ManagerPolicyUrl(lotId)}/versions/{policyVersionId}";

    /// <summary>
    /// Builds a draft body with the given number of clauses.
    /// </summary>
    /// <param name="title">Policy title.</param>
    /// <param name="clauseCount">Number of clauses.</param>
    /// <returns>The request body.</returns>
    private static object DraftBody(string title, int clauseCount) => new
    {
        title,
        clauses = Enumerable.Range(1, clauseCount)
            .Select(i => new { title = $"Điều {i}", body = $"Nội dung **điều {i}**.\nDòng hai." })
            .ToArray()
    };

    /// <summary>
    /// Saves a draft as the manager.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="manager">Lot manager (or admin).</param>
    /// <param name="title">Policy title.</param>
    /// <param name="clauseCount">Number of clauses.</param>
    /// <returns>The saved draft.</returns>
    private async Task<PolicyData> SaveDraftAsync(Guid lotId, TestUser manager, string title, int clauseCount = 2)
    {
        var result = await PutAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lotId)}/draft", DraftBody(title, clauseCount), manager);
        Assert.True(result.Status == HttpStatusCode.OK, result.Body);
        return result.Data!.Draft!;
    }

    /// <summary>
    /// Saves a draft and publishes it as the manager.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="manager">Lot manager (or admin).</param>
    /// <param name="title">Policy title.</param>
    /// <param name="clauseCount">Number of clauses.</param>
    /// <returns>The version now in force.</returns>
    private async Task<PolicyData> PublishAsync(Guid lotId, TestUser manager, string title, int clauseCount = 2)
    {
        await SaveDraftAsync(lotId, manager, title, clauseCount);
        var result = await PostAsync<ManagerPolicyData>($"{ManagerPolicyUrl(lotId)}/publish", null, manager);
        Assert.True(result.Status == HttpStatusCode.OK, result.Body);
        return result.Data!.Published!;
    }

    /// <summary>
    /// A new customer accepts the version in force at the lot.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="policyVersionId">Version in force.</param>
    /// <returns>A task that completes when the acceptance is recorded.</returns>
    private async Task AcceptAsNewCustomerAsync(Guid lotId, Guid policyVersionId)
    {
        var result = await PostAsync<PolicyAcceptanceData>($"{Base}/{lotId}/policy/acceptances", new { policyVersionId }, NewUser());
        Assert.True(result.Status == HttpStatusCode.OK, result.Body);
    }

    /// <summary>
    /// A lot that never published a policy of its own (even with a draft) has an empty history.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task History_LotNeverPublished_IsEmpty()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await SaveDraftAsync(lot.Id, manager, "Nháp chưa công bố");

        // Act
        var result = await GetAsync<List<PolicyHistoryItemData>>(HistoryUrl(lot.Id), manager);

        // Assert
        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data.Should().BeEmpty();
        result.Body.Should().Contain("\"data\":[]");
    }

    /// <summary>
    /// Published versions are listed newest first with their status, superseded time, clause count and
    /// acceptance count; the draft and the SPACEIN default never appear.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task History_ListsPublishedVersionsNewestFirst_WithSupersededAtAndAcceptanceCounts()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var v1 = await PublishAsync(lot.Id, manager, "Nội quy v1", clauseCount: 3);
        await AcceptAsNewCustomerAsync(lot.Id, v1.PolicyVersionId);
        await AcceptAsNewCustomerAsync(lot.Id, v1.PolicyVersionId);
        await Task.Delay(20);
        var v2 = await PublishAsync(lot.Id, manager, "Nội quy v2", clauseCount: 1);
        await AcceptAsNewCustomerAsync(lot.Id, v2.PolicyVersionId);

        // Act
        var beforeReset = await GetAsync<List<PolicyHistoryItemData>>(HistoryUrl(lot.Id), manager);
        await Task.Delay(20);
        (await DeleteAsync<ManagerPolicyData>(ManagerPolicyUrl(lot.Id), manager)).Status.Should().Be(HttpStatusCode.OK);
        var draft = await SaveDraftAsync(lot.Id, manager, "Nháp sau khi về mặc định");
        var afterReset = await GetAsync<List<PolicyHistoryItemData>>(HistoryUrl(lot.Id), manager);

        // Assert: while v2 is in force it is Published with no superseded time
        beforeReset.Status.Should().Be(HttpStatusCode.OK, beforeReset.Body);
        var before = beforeReset.Data!;
        before.Select(x => x.PolicyVersionId).Should().Equal(v2.PolicyVersionId, v1.PolicyVersionId);
        before[0].Status.Should().Be("Published");
        before[0].SupersededAt.Should().BeNull();
        beforeReset.Body.Should().Contain("\"supersededAt\":null");
        before[1].Status.Should().Be("Superseded");
        before[1].SupersededAt.Should().NotBeNull();

        // Assert: after going back to the default both are superseded and the draft is not listed
        afterReset.Status.Should().Be(HttpStatusCode.OK, afterReset.Body);
        var items = afterReset.Data!;
        items.Should().HaveCount(2);
        items.Select(x => x.PolicyVersionId).Should().NotContain(draft.PolicyVersionId);
        items.Select(x => x.PolicyVersionId).Should().NotContain(DefaultParkingPolicySeed.Id);

        var latest = items[0];
        latest.PolicyVersionId.Should().Be(v2.PolicyVersionId);
        latest.VersionNumber.Should().Be(2);
        latest.Title.Should().Be("Nội quy v2");
        latest.Status.Should().Be("Superseded");
        latest.PublishedAt.Should().Be(v2.PublishedAt!.Value);
        latest.SupersededAt.Should().NotBeNull();
        latest.SupersededAt!.Value.Should().BeAfter(latest.PublishedAt);
        latest.ClauseCount.Should().Be(1);
        latest.AcceptanceCount.Should().Be(1);

        var first = items[1];
        first.PolicyVersionId.Should().Be(v1.PolicyVersionId);
        first.VersionNumber.Should().Be(1);
        first.Status.Should().Be("Superseded");
        first.SupersededAt.Should().Be(before[1].SupersededAt);
        first.SupersededAt!.Value.Should().BeOnOrAfter(latest.PublishedAt);
        first.ClauseCount.Should().Be(3);
        first.AcceptanceCount.Should().Be(2);

        afterReset.Body.Should().MatchRegex("\"publishedAt\":\"[^\"]+Z\"");
        afterReset.Body.Should().MatchRegex("\"supersededAt\":\"[^\"]+Z\"");
    }

    /// <summary>
    /// The detail of a superseded version has its full clauses, content hash and acceptance count.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Version_ReturnsFullContent_Hash_AndAcceptanceCount()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var v1 = await PublishAsync(lot.Id, manager, "Nội quy v1", clauseCount: 3);
        await AcceptAsNewCustomerAsync(lot.Id, v1.PolicyVersionId);
        await PublishAsync(lot.Id, manager, "Nội quy v2");
        var storedHash = await Factory.WithDbAsync(db => db.ParkingPolicyVersions
            .Where(v => v.Id == v1.PolicyVersionId).Select(v => v.ContentHash).SingleAsync());

        // Act
        var result = await GetAsync<PolicyVersionDetailData>(VersionUrl(lot.Id, v1.PolicyVersionId), manager);

        // Assert
        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var detail = result.Data!;
        detail.PolicyVersionId.Should().Be(v1.PolicyVersionId);
        detail.LotId.Should().Be(lot.Id);
        detail.IsDefault.Should().BeFalse();
        detail.VersionNumber.Should().Be(1);
        detail.Title.Should().Be("Nội quy v1");
        detail.Clauses.Should().HaveCount(3);
        detail.Clauses[0].Should().Be(new PolicyClauseData("Điều 1", "Nội dung **điều 1**.\nDòng hai."));
        detail.PublishedAt.Should().Be(v1.PublishedAt);
        detail.Status.Should().Be("Superseded");
        detail.SupersededAt.Should().NotBeNull();
        detail.AcceptanceCount.Should().Be(1);
        detail.ContentHash.Should().Be(storedHash).And.MatchRegex("^[0-9a-f]{64}$");
    }

    /// <summary>
    /// The version in force is returned as Published with no superseded time.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Version_InForce_IsPublished_WithoutSupersededAt()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var v1 = await PublishAsync(lot.Id, manager, "Nội quy đang áp dụng");

        // Act
        var result = await GetAsync<PolicyVersionDetailData>(VersionUrl(lot.Id, v1.PolicyVersionId), manager);

        // Assert
        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Status.Should().Be("Published");
        result.Data.SupersededAt.Should().BeNull();
        result.Data.AcceptanceCount.Should().Be(0);
    }

    /// <summary>
    /// A version of another lot, the lot's draft, the SPACEIN default or an unknown id answer 404 POLICY_VERSION_NOT_FOUND.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Version_NotOneOfTheLotsPublishedVersions_Returns404()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await PublishAsync(lot.Id, manager, "Nội quy bãi này");
        var draft = await SaveDraftAsync(lot.Id, manager, "Nháp bãi này");
        var otherManager = NewManager();
        var otherLot = await CreateOkAsync(otherManager);
        var otherVersion = await PublishAsync(otherLot.Id, otherManager, "Nội quy bãi khác");

        // Act
        var results = new[]
        {
            await GetAsync<PolicyVersionDetailData>(VersionUrl(lot.Id, otherVersion.PolicyVersionId), manager),
            await GetAsync<PolicyVersionDetailData>(VersionUrl(lot.Id, draft.PolicyVersionId), manager),
            await GetAsync<PolicyVersionDetailData>(VersionUrl(lot.Id, DefaultParkingPolicySeed.Id), manager),
            await GetAsync<PolicyVersionDetailData>(VersionUrl(lot.Id, Guid.NewGuid()), manager)
        };

        // Assert
        results.Should().OnlyContain(r => r.Status == HttpStatusCode.NotFound);
        results.Should().OnlyContain(r => r.ErrorCode == "POLICY_VERSION_NOT_FOUND");
        results.Should().OnlyContain(r => r.Message == "Không tìm thấy phiên bản chính sách này.");
    }

    /// <summary>
    /// A manager of another lot and a customer get 403 on both routes; an admin reads any lot;
    /// an unknown lot answers 404 PARKING_LOT_NOT_FOUND.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Access_OnlyLotManagerOrAdmin()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var v1 = await PublishAsync(lot.Id, manager, "Nội quy v1");
        var stranger = NewManager();
        await CreateOkAsync(stranger);
        var customer = NewUser();
        var admin = NewAdmin();

        // Act
        var strangerResults = new[]
        {
            await GetAsync<List<PolicyHistoryItemData>>(HistoryUrl(lot.Id), stranger),
            await GetAsync<List<PolicyHistoryItemData>>(VersionUrl(lot.Id, v1.PolicyVersionId), stranger)
        };
        var customerResults = new[]
        {
            await GetAsync<List<PolicyHistoryItemData>>(HistoryUrl(lot.Id), customer),
            await GetAsync<List<PolicyHistoryItemData>>(VersionUrl(lot.Id, v1.PolicyVersionId), customer)
        };
        var adminHistory = await GetAsync<List<PolicyHistoryItemData>>(HistoryUrl(lot.Id), admin);
        var adminVersion = await GetAsync<PolicyVersionDetailData>(VersionUrl(lot.Id, v1.PolicyVersionId), admin);
        var unknownLot = new[]
        {
            await GetAsync<List<PolicyHistoryItemData>>(HistoryUrl(Guid.NewGuid()), admin),
            await GetAsync<List<PolicyHistoryItemData>>(VersionUrl(Guid.NewGuid(), v1.PolicyVersionId), admin)
        };

        // Assert
        strangerResults.Should().OnlyContain(r => r.Status == HttpStatusCode.Forbidden);
        strangerResults.Should().OnlyContain(r => r.ErrorCode == "FORBIDDEN");
        customerResults.Should().OnlyContain(r => r.Status == HttpStatusCode.Forbidden);
        adminHistory.Status.Should().Be(HttpStatusCode.OK, adminHistory.Body);
        adminHistory.Data!.Select(x => x.PolicyVersionId).Should().Equal(v1.PolicyVersionId);
        adminVersion.Status.Should().Be(HttpStatusCode.OK, adminVersion.Body);
        adminVersion.Data!.Title.Should().Be("Nội quy v1");
        unknownLot.Should().OnlyContain(r => r.Status == HttpStatusCode.NotFound);
        unknownLot.Should().OnlyContain(r => r.ErrorCode == "PARKING_LOT_NOT_FOUND");
    }
}
