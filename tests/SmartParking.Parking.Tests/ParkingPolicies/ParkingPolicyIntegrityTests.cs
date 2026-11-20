using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Features.ParkingPolicies.Commands.DiscardLotPolicyDraft;
using SmartParking.Parking.Application.Features.ParkingPolicies.Commands.SaveLotPolicyDraft;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.Tests.ParkingPolicies;

/// <summary>
/// Evidence integrity of parking policies: races between editing and publishing, the content hash kept with an
/// acceptance, deactivated lots, and acceptances surviving a reset to the SPACEIN default.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ParkingPolicyIntegrityTests : ParkingApiTestBase
{
    private static readonly LotCaller AdminCaller = new(Guid.NewGuid(), IsAdmin: true, IsManager: false, IsStaff: false);

    /// <summary>
    /// Creates the test class over the shared API factory.
    /// </summary>
    /// <param name="factory">The shared Parking API factory.</param>
    public ParkingPolicyIntegrityTests(ParkingApiFactory factory) : base(factory) { }

    /// <summary>
    /// Saves a draft through the manager API.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="manager">Lot manager.</param>
    /// <param name="title">Policy title.</param>
    /// <returns>A task that completes when the draft is saved.</returns>
    private async Task SaveDraftAsync(Guid lotId, TestUser manager, string title)
    {
        var body = new { title, clauses = new[] { new { title = "Điều 1", body = $"Nội dung {title}." } } };
        var result = await PutAsync<ManagerPolicyData>($"{ManagerBase}/{lotId}/policy/draft", body, manager);
        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
    }

    /// <summary>
    /// Publishes the lot's draft through the manager API.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="manager">Lot manager.</param>
    /// <returns>The id of the version now in force.</returns>
    private async Task<Guid> PublishDraftAsync(Guid lotId, TestUser manager)
    {
        var result = await PostAsync<ManagerPolicyData>($"{ManagerBase}/{lotId}/policy/publish", null, manager);
        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        return result.Data!.Published!.PolicyVersionId;
    }

    /// <summary>
    /// Accepts a version through the customer API.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="policyVersionId">Version in force.</param>
    /// <param name="customer">Customer.</param>
    /// <returns>The API result.</returns>
    private Task<ApiResult<PolicyAcceptanceData>> AcceptAsync(Guid lotId, Guid policyVersionId, TestUser customer) =>
        PostAsync<PolicyAcceptanceData>($"{Base}/{lotId}/policy/acceptances", new { policyVersionId }, customer);

    /// <summary>
    /// Reads a version row straight from the database.
    /// </summary>
    /// <param name="id">Version id.</param>
    /// <returns>The row, or null when it no longer exists.</returns>
    private Task<ParkingPolicyVersion?> ReadVersionAsync(Guid id) =>
        Factory.WithDbAsync(db => db.ParkingPolicyVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id));

    /// <summary>
    /// Runs a handler in its own scope, with a policy repository that lets another request publish the draft
    /// right after the handler has read it (the race the Status concurrency token guards against).
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="manager">Manager who publishes concurrently.</param>
    /// <param name="run">Runs the handler built from the scope's services and the interleaving repository.</param>
    /// <returns>A task that completes when the handler has run.</returns>
    private async Task RunWithConcurrentPublishAsync(
        Guid lotId, TestUser manager, Func<IServiceProvider, IParkingPolicyRepository, Task> run)
    {
        using var scope = Factory.Services.CreateScope();
        var repository = new PublishAfterDraftReadRepository(
            scope.ServiceProvider.GetRequiredService<IParkingPolicyRepository>(),
            () => PublishDraftAsync(lotId, manager));

        await run(scope.ServiceProvider, repository);
    }

    /// <summary>
    /// H1: saving a draft that another request published after we read it fails with 400 CONFLICT
    /// and leaves the published version (its content hash) untouched.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task SaveDraft_RacingWithPublish_Returns400Conflict_AndKeepsPublishedContent()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await SaveDraftAsync(lot.Id, manager, "Bản sẽ công bố");
        var draftId = (await Factory.WithDbAsync(db => db.ParkingPolicyVersions.AsNoTracking()
            .SingleAsync(v => v.ParkingLotId == lot.Id && v.Status == ParkingPolicyStatus.Draft))).Id;

        // Act
        Func<Task> act = () => RunWithConcurrentPublishAsync(lot.Id, manager, (services, repository) =>
            new SaveLotPolicyDraftHandler(
                    services.GetRequiredService<IParkingLotRepository>(),
                    repository,
                    services.GetRequiredService<LotAccess>(),
                    services.GetRequiredService<IUnitOfWork>(),
                    services.GetRequiredService<TimeProvider>())
                .Handle(
                    new SaveLotPolicyDraftCommand(AdminCaller, lot.Id, "Bản ghi đè", [new PolicyClauseInput("Điều 1", "Ghi đè.")]),
                    CancellationToken.None));

        // Assert
        var thrown = (await act.Should().ThrowAsync<ConflictException>()).Which;
        thrown.ErrorCode.Should().Be("CONFLICT");
        ErrorKinds.ToStatusCode(thrown.Kind).Should().Be(400);
        thrown.Message.Should().Be("Chính sách bãi đỗ vừa được thay đổi bởi thao tác khác. Vui lòng tải lại và thử lại.");

        var published = await ReadVersionAsync(draftId);
        published!.Status.Should().Be(ParkingPolicyStatus.Published);
        published.Title.Should().Be("Bản sẽ công bố");
        published.ContentHash.Should().Be(ParkingPolicyVersion.ComputeContentHash(published.Title, published.ClausesJson));
    }

    /// <summary>
    /// H1: discarding a draft that another request published after we read it fails with 400 CONFLICT
    /// and the published version is not deleted.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task DiscardDraft_RacingWithPublish_Returns400Conflict_AndKeepsPublishedRow()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await SaveDraftAsync(lot.Id, manager, "Bản sẽ công bố");
        var before = await Factory.WithDbAsync(db => db.ParkingPolicyVersions.AsNoTracking()
            .SingleAsync(v => v.ParkingLotId == lot.Id && v.Status == ParkingPolicyStatus.Draft));

        // Act
        Func<Task> act = () => RunWithConcurrentPublishAsync(lot.Id, manager, (services, repository) =>
            new DiscardLotPolicyDraftHandler(
                    services.GetRequiredService<IParkingLotRepository>(),
                    repository,
                    services.GetRequiredService<LotAccess>(),
                    services.GetRequiredService<IUnitOfWork>())
                .Handle(new DiscardLotPolicyDraftCommand(AdminCaller, lot.Id), CancellationToken.None));

        // Assert
        var thrown = (await act.Should().ThrowAsync<ConflictException>()).Which;
        thrown.ErrorCode.Should().Be("CONFLICT");
        ErrorKinds.ToStatusCode(thrown.Kind).Should().Be(400);

        var published = await ReadVersionAsync(before.Id);
        published.Should().NotBeNull("a published version is evidence and must never be deleted");
        published!.Status.Should().Be(ParkingPolicyStatus.Published);
        published.ContentHash.Should().Be(before.ContentHash);
    }

    /// <summary>
    /// M2: an acceptance keeps the content hash of the version that was in force (own policy and default).
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Accept_StoresTheContentHashOfTheAcceptedVersion()
    {
        // Arrange
        var manager = NewManager();
        var ownLot = await CreateOkAsync(manager);
        var defaultLot = await CreateOkAsync(NewManager());
        await SaveDraftAsync(ownLot.Id, manager, $"Nội quy {Tag()}");
        var versionId = await PublishDraftAsync(ownLot.Id, manager);
        var customer = NewUser();

        // Act
        (await AcceptAsync(ownLot.Id, versionId, customer)).Status.Should().Be(HttpStatusCode.OK);
        (await AcceptAsync(defaultLot.Id, DefaultParkingPolicySeed.Id, customer)).Status.Should().Be(HttpStatusCode.OK);

        // Assert
        var rows = await Factory.WithDbAsync(db => db.ParkingPolicyAcceptances.AsNoTracking()
            .Where(a => a.UserId == customer.UserId)
            .Join(db.ParkingPolicyVersions, a => a.PolicyVersionId, v => v.Id, (a, v) => new { a.ContentHash, VersionHash = v.ContentHash })
            .ToListAsync());
        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(r => r.ContentHash == r.VersionHash && r.ContentHash.Length == 64);
    }

    /// <summary>
    /// M1: a version that has acceptances cannot be deleted (the acceptance foreign key restricts).
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task VersionWithAcceptances_CannotBeDeleted()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await SaveDraftAsync(lot.Id, manager, $"Nội quy {Tag()}");
        var versionId = await PublishDraftAsync(lot.Id, manager);
        (await AcceptAsync(lot.Id, versionId, NewUser())).Status.Should().Be(HttpStatusCode.OK);

        // Act
        var act = () => Factory.WithDbAsync(db => db.ParkingPolicyVersions.Where(v => v.Id == versionId).ExecuteDeleteAsync());

        // Assert
        await act.Should().ThrowAsync<Microsoft.Data.SqlClient.SqlException>();
        (await ReadVersionAsync(versionId)).Should().NotBeNull();
    }

    /// <summary>
    /// L1 and nit: a deactivated lot's policy is hidden from customers and cannot be accepted, by admins neither.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task DeactivatedLot_PolicyRoutesReturn404_ForCustomersAndAdmins()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());
        var admin = NewAdmin();
        (await PostAsync<object>(DeactivateUrl(lot.Id), null, admin)).Status.Should().Be(HttpStatusCode.OK);
        var customer = NewUser();

        // Act
        var read = await GetAsync<PolicyData>($"{Base}/{lot.Id}/policy", customer);
        var accept = await AcceptAsync(lot.Id, DefaultParkingPolicySeed.Id, customer);
        var adminAccept = await AcceptAsync(lot.Id, DefaultParkingPolicySeed.Id, admin);

        // Assert
        read.Status.Should().Be(HttpStatusCode.NotFound, read.Body);
        accept.Status.Should().Be(HttpStatusCode.NotFound, accept.Body);
        adminAccept.Status.Should().Be(HttpStatusCode.NotFound, adminAccept.Body);
    }

    /// <summary>
    /// After a reset to the SPACEIN default, a customer who only accepted the lot's own policy must accept the
    /// default; the old acceptance is kept as evidence. A customer who accepted the default earlier is covered.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task ResetToDefault_RequiresAcceptingTheDefault_UnlessAcceptedBefore_AndKeepsOldAcceptance()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var otherLot = await CreateOkAsync(NewManager());
        await SaveDraftAsync(lot.Id, manager, $"Nội quy {Tag()}");
        var ownVersion = await PublishDraftAsync(lot.Id, manager);

        var onlyOwn = NewUser();
        var defaultBefore = NewUser();
        (await AcceptAsync(lot.Id, ownVersion, onlyOwn)).Status.Should().Be(HttpStatusCode.OK);
        (await AcceptAsync(otherLot.Id, DefaultParkingPolicySeed.Id, defaultBefore)).Status.Should().Be(HttpStatusCode.OK);
        (await AcceptAsync(lot.Id, ownVersion, defaultBefore)).Status.Should().Be(HttpStatusCode.OK);

        // Act
        var reset = await DeleteAsync<ManagerPolicyData>($"{ManagerBase}/{lot.Id}/policy", manager);
        var seenByOnlyOwn = await GetAsync<PolicyData>($"{Base}/{lot.Id}/policy", onlyOwn);
        var seenByDefaultBefore = await GetAsync<PolicyData>($"{Base}/{lot.Id}/policy", defaultBefore);

        // Assert
        reset.Status.Should().Be(HttpStatusCode.OK, reset.Body);
        seenByOnlyOwn.Data!.PolicyVersionId.Should().Be(DefaultParkingPolicySeed.Id);
        seenByOnlyOwn.Data.Accepted.Should().BeFalse();
        seenByDefaultBefore.Data!.PolicyVersionId.Should().Be(DefaultParkingPolicySeed.Id);
        seenByDefaultBefore.Data.Accepted.Should().BeTrue();

        var kept = await Factory.WithDbAsync(db => db.ParkingPolicyAcceptances.AsNoTracking()
            .CountAsync(a => a.PolicyVersionId == ownVersion));
        kept.Should().Be(2, "acceptances of the superseded version stay as evidence");
        (await ReadVersionAsync(ownVersion))!.Status.Should().Be(ParkingPolicyStatus.Superseded);
    }

    /// <summary>
    /// Wraps the real policy repository and runs a callback right after the first draft read, so that another
    /// request changes the row between our read and our save.
    /// </summary>
    private sealed class PublishAfterDraftReadRepository : IParkingPolicyRepository
    {
        private readonly IParkingPolicyRepository _inner;
        private readonly Func<Task> _afterDraftRead;
        private bool _fired;

        /// <summary>
        /// Creates the wrapper.
        /// </summary>
        /// <param name="inner">The real repository of the scope.</param>
        /// <param name="afterDraftRead">Runs once, after the first non-null draft read.</param>
        public PublishAfterDraftReadRepository(IParkingPolicyRepository inner, Func<Task> afterDraftRead)
        {
            _inner = inner;
            _afterDraftRead = afterDraftRead;
        }

        /// <summary>
        /// Reads through the real repository, then fires the callback once after a draft read.
        /// </summary>
        /// <param name="parkingLotId">Lot.</param>
        /// <param name="status">Status to read.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The version, or null.</returns>
        public async Task<ParkingPolicyVersion?> GetByStatusAsync(Guid? parkingLotId, ParkingPolicyStatus status, CancellationToken cancellationToken = default)
        {
            var version = await _inner.GetByStatusAsync(parkingLotId, status, cancellationToken);
            if (!_fired && status == ParkingPolicyStatus.Draft && version != null)
            {
                _fired = true;
                await _afterDraftRead();
            }

            return version;
        }

        /// <summary>
        /// Forwards to the real repository.
        /// </summary>
        /// <param name="parkingLotId">Lot.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The highest published version number.</returns>
        public Task<int> GetLatestPublishedVersionNumberAsync(Guid? parkingLotId, CancellationToken cancellationToken = default) =>
            _inner.GetLatestPublishedVersionNumberAsync(parkingLotId, cancellationToken);

        /// <summary>
        /// Forwards to the real repository.
        /// </summary>
        /// <param name="parkingLotId">Lot.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The lot's published versions, newest first.</returns>
        public Task<IReadOnlyList<PolicyHistoryEntry>> GetPublishedHistoryAsync(Guid parkingLotId, CancellationToken cancellationToken = default) =>
            _inner.GetPublishedHistoryAsync(parkingLotId, cancellationToken);

        /// <summary>
        /// Forwards to the real repository.
        /// </summary>
        /// <param name="parkingLotId">Lot.</param>
        /// <param name="policyVersionId">Version.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The version with its acceptance count, or null.</returns>
        public Task<PolicyVersionWithAcceptances?> GetPublishedVersionAsync(Guid parkingLotId, Guid policyVersionId, CancellationToken cancellationToken = default) =>
            _inner.GetPublishedVersionAsync(parkingLotId, policyVersionId, cancellationToken);

        /// <summary>
        /// Forwards to the real repository.
        /// </summary>
        /// <param name="version">The version to add.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that completes when the version is tracked.</returns>
        public Task AddVersionAsync(ParkingPolicyVersion version, CancellationToken cancellationToken = default) =>
            _inner.AddVersionAsync(version, cancellationToken);

        /// <summary>
        /// Forwards to the real repository.
        /// </summary>
        /// <param name="parkingLotId">Lot.</param>
        /// <param name="publishedBy">Publisher.</param>
        /// <param name="nowUtc">Current UTC time.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Whether a draft was published.</returns>
        public Task<bool> PublishDraftAsync(Guid parkingLotId, Guid publishedBy, DateTime nowUtc, CancellationToken cancellationToken = default) =>
            _inner.PublishDraftAsync(parkingLotId, publishedBy, nowUtc, cancellationToken);

        /// <summary>
        /// Forwards to the real repository.
        /// </summary>
        /// <param name="draft">The draft to remove.</param>
        public void RemoveDraft(ParkingPolicyVersion draft) => _inner.RemoveDraft(draft);

        /// <summary>
        /// Forwards to the real repository.
        /// </summary>
        /// <param name="userId">Customer.</param>
        /// <param name="policyVersionId">Version.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The acceptance, or null.</returns>
        public Task<ParkingPolicyAcceptance?> GetAcceptanceAsync(Guid userId, Guid policyVersionId, CancellationToken cancellationToken = default) =>
            _inner.GetAcceptanceAsync(userId, policyVersionId, cancellationToken);

        /// <summary>
        /// Forwards to the real repository.
        /// </summary>
        /// <param name="acceptance">The acceptance to add.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that completes when the acceptance is tracked.</returns>
        public Task AddAcceptanceAsync(ParkingPolicyAcceptance acceptance, CancellationToken cancellationToken = default) =>
            _inner.AddAcceptanceAsync(acceptance, cancellationToken);
    }
}
