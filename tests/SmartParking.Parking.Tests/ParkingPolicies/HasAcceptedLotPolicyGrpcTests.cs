using System.Net;
using Grpc.Core;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Tests.API;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Parking.Tests.ParkingPolicies;

/// <summary>
/// gRPC HasAcceptedLotPolicy (Booking asks it before a reservation): the state is set up through the REST API
/// and read back through the gRPC service over the real handler and test database.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class HasAcceptedLotPolicyGrpcTests : ParkingApiTestBase
{
    /// <summary>
    /// Creates the test class over the shared API factory.
    /// </summary>
    /// <param name="factory">The shared Parking API factory.</param>
    public HasAcceptedLotPolicyGrpcTests(ParkingApiFactory factory) : base(factory) { }

    /// <summary>
    /// Calls the RPC with a gRPC service built over the API's own MediatR pipeline.
    /// </summary>
    /// <param name="userId">User id as sent on the wire.</param>
    /// <param name="lotId">Lot id as sent on the wire.</param>
    /// <returns>The RPC response.</returns>
    private async Task<HasAcceptedLotPolicyResponse> CallAsync(string userId, string lotId)
    {
        using var scope = Factory.Services.CreateScope();
        var service = new ParkingLotGrpcService(
            scope.ServiceProvider.GetRequiredService<ISender>(),
            Mock.Of<ILogger<ParkingLotGrpcService>>());

        return await service.HasAcceptedLotPolicy(
            new HasAcceptedLotPolicyRequest { UserId = userId, LotId = lotId },
            new TestServerCallContext());
    }

    /// <summary>
    /// Accepts a policy version at a lot through the customer API.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="policyVersionId">Version in force.</param>
    /// <param name="customer">Customer.</param>
    /// <returns>A task that completes when the acceptance is stored.</returns>
    private async Task AcceptAsync(Guid lotId, Guid policyVersionId, TestUser customer)
    {
        var result = await PostAsync<object>($"{Base}/{lotId}/policy/acceptances", new { policyVersionId }, customer);
        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
    }

    /// <summary>
    /// Saves a one-clause draft and publishes it as the lot's manager.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="manager">Lot manager.</param>
    /// <returns>The id of the version now in force.</returns>
    private async Task<Guid> PublishAsync(Guid lotId, TestUser manager)
    {
        var body = new { title = $"Nội quy {Tag()}", clauses = new[] { new { title = "Điều 1", body = "Nội dung." } } };
        (await PutAsync<object>($"{ManagerBase}/{lotId}/policy/draft", body, manager)).Status.Should().Be(HttpStatusCode.OK);
        (await PostAsync<object>($"{ManagerBase}/{lotId}/policy/publish", null, manager)).Status.Should().Be(HttpStatusCode.OK);

        var policy = await GetAsync<PolicyData>($"{Base}/{lotId}/policy", NewUser());
        return policy.Data!.PolicyVersionId;
    }

    /// <summary>
    /// A lot on the SPACEIN default: false before the customer accepts it, true after, with the default's id.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task DefaultPolicy_NotAccepted_ThenAccepted()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());
        var customer = NewUser();

        // Act
        var before = await CallAsync(customer.UserId.ToString(), lot.Id.ToString());
        await AcceptAsync(lot.Id, DefaultParkingPolicySeed.Id, customer);
        var after = await CallAsync(customer.UserId.ToString(), lot.Id.ToString());

        // Assert
        before.Accepted.Should().BeFalse();
        before.PolicyVersionId.Should().Be(DefaultParkingPolicySeed.Id.ToString());
        after.Accepted.Should().BeTrue();
        after.PolicyVersionId.Should().Be(DefaultParkingPolicySeed.Id.ToString());
    }

    /// <summary>
    /// A lot with its own policy: accepted version gives true; a newly published version gives false again.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task OwnPolicy_Accepted_ThenNewVersionPublished_IsFalse()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var customer = NewUser();
        var v1 = await PublishAsync(lot.Id, manager);
        await AcceptAsync(lot.Id, v1, customer);

        // Act
        var accepted = await CallAsync(customer.UserId.ToString(), lot.Id.ToString());
        var v2 = await PublishAsync(lot.Id, manager);
        var afterNewVersion = await CallAsync(customer.UserId.ToString(), lot.Id.ToString());

        // Assert
        accepted.Accepted.Should().BeTrue();
        accepted.PolicyVersionId.Should().Be(v1.ToString());
        afterNewVersion.Accepted.Should().BeFalse();
        afterNewVersion.PolicyVersionId.Should().Be(v2.ToString());
    }

    /// <summary>
    /// Accepting the SPACEIN default does not count for a lot that has its own policy.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task DefaultAccepted_DoesNotCoverALotWithItsOwnPolicy()
    {
        // Arrange
        var manager = NewManager();
        var defaultLot = await CreateOkAsync(NewManager());
        var ownLot = await CreateOkAsync(manager);
        var customer = NewUser();
        await AcceptAsync(defaultLot.Id, DefaultParkingPolicySeed.Id, customer);
        await PublishAsync(ownLot.Id, manager);

        // Act
        var result = await CallAsync(customer.UserId.ToString(), ownLot.Id.ToString());

        // Assert
        result.Accepted.Should().BeFalse();
    }

    /// <summary>
    /// An unknown lot is reported as NotFound, like GetParkingLotById.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task UnknownLot_ThrowsNotFound()
    {
        // Act
        var act = () => CallAsync(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());

        // Assert
        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.NotFound);
    }

    /// <summary>
    /// A deactivated lot is reported as NotFound even when the customer accepted its policy earlier,
    /// so Booking falls back to the errors it gave before the policy check.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task DeactivatedLot_ThrowsNotFound()
    {
        // Arrange
        var lot = await CreateOkAsync(NewManager());
        var customer = NewUser();
        await AcceptAsync(lot.Id, DefaultParkingPolicySeed.Id, customer);
        (await PostAsync<object>(DeactivateUrl(lot.Id), null, NewAdmin())).Status.Should().Be(HttpStatusCode.OK);

        // Act
        var act = () => CallAsync(customer.UserId.ToString(), lot.Id.ToString());

        // Assert
        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.NotFound);
    }

    /// <summary>
    /// A malformed or empty user or lot id is rejected as InvalidArgument before any lookup.
    /// </summary>
    /// <param name="userId">User id on the wire.</param>
    /// <param name="lotId">Lot id on the wire.</param>
    /// <returns>A task that completes when the test has run.</returns>
    [Theory]
    [InlineData("not-a-guid", "11111111-1111-1111-1111-111111111111")]
    [InlineData("", "11111111-1111-1111-1111-111111111111")]
    [InlineData("00000000-0000-0000-0000-000000000000", "11111111-1111-1111-1111-111111111111")]
    [InlineData("11111111-1111-1111-1111-111111111111", "LOT-CODE")]
    [InlineData("11111111-1111-1111-1111-111111111111", "")]
    [InlineData("11111111-1111-1111-1111-111111111111", "00000000-0000-0000-0000-000000000000")]
    public async Task MalformedIds_ThrowInvalidArgument(string userId, string lotId)
    {
        // Act
        var act = () => CallAsync(userId, lotId);

        // Assert
        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    /// <summary>
    /// Windows (CR LF) and old Mac (CR) line breaks in a pasted draft are stored as line feeds.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task SaveDraft_PastedLineBreaks_AreStoredAsLineFeeds()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var body = new
        {
            title = "Nội quy\r\nbãi",
            clauses = new[] { new { title = "Điều\r1", body = "Dòng 1\r\nDòng 2\rDòng 3" } }
        };

        // Act
        var result = await PutAsync<ManagerPolicyData>($"{ManagerBase}/{lot.Id}/policy/draft", body, manager);

        // Assert
        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Draft!.Title.Should().Be("Nội quy\nbãi");
        result.Data.Draft.Clauses[0].Title.Should().Be("Điều\n1");
        result.Data.Draft.Clauses[0].Body.Should().Be("Dòng 1\nDòng 2\nDòng 3");
    }
}
