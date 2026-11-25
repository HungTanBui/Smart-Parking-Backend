using System.Data.Common;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Repositories;
using SmartParking.Parking.Tests.Infrastructure;
using Xunit.Abstractions;

namespace SmartParking.Parking.Tests.ParkingPolicies;

/// <summary>
/// The policy history is capped at the newest versions and read in one SQL statement without the clause text.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ParkingPolicyHistoryLimitTests : ParkingApiTestBase
{
    private const int SeededVersions = IParkingPolicyRepository.MaxHistoryEntries + 5;

    private readonly ITestOutputHelper _output;

    /// <summary>
    /// Creates the test class over the shared API factory.
    /// </summary>
    /// <param name="factory">The shared Parking API factory.</param>
    /// <param name="output">Test output, used to print the SQL that ran.</param>
    public ParkingPolicyHistoryLimitTests(ParkingApiFactory factory, ITestOutputHelper output) : base(factory)
    {
        _output = output;
    }

    /// <summary>
    /// History URL of a lot.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <returns>The URL.</returns>
    private static string HistoryUrl(Guid lotId) => $"{ManagerBase}/{lotId}/policy/history";

    /// <summary>
    /// Clause count given to a seeded version, so rows have different, checkable counts.
    /// </summary>
    /// <param name="versionNumber">Version number.</param>
    /// <returns>Between 1 and 3 clauses.</returns>
    private static int ClauseCountOf(int versionNumber) => versionNumber % 3 + 1;

    /// <summary>
    /// Inserts <see cref="SeededVersions"/> versions straight into the database: all superseded but the last,
    /// which is in force. Faster than publishing through the API one by one.
    /// </summary>
    /// <param name="lotId">Lot.</param>
    /// <param name="managerId">Publisher recorded on each version.</param>
    /// <returns>A task that completes when the versions are saved.</returns>
    private async Task SeedVersionsAsync(Guid lotId, Guid managerId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ParkingDbContext>();
        var start = DateTime.UtcNow.AddDays(-1);
        for (var n = 1; n <= SeededVersions; n++)
        {
            // Bodies contain quotes and JSON-like text: the count must come from the JSON structure, not the text
            var clauses = Enumerable.Range(1, ClauseCountOf(n))
                .Select(i => new PolicyClause($"Điều {i}", $"Nội dung \"title\": [{i}], bản {n}"))
                .ToList();
            var version = ParkingPolicyVersion.CreateDraft(lotId, n, $"Nội quy v{n}", clauses, start);
            version.Publish(n, managerId, start.AddMinutes(n));
            if (n < SeededVersions)
            {
                version.Supersede(start.AddMinutes(n + 1));
            }

            db.ParkingPolicyVersions.Add(version);
        }

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// A lot with more versions than the cap gets only the newest ones, newest first, with correct counts.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task History_MoreThanCap_ReturnsNewestHundred_NewestFirst()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await SeedVersionsAsync(lot.Id, manager.UserId);
        var expectedNumbers = Enumerable
            .Range(SeededVersions - IParkingPolicyRepository.MaxHistoryEntries + 1, IParkingPolicyRepository.MaxHistoryEntries)
            .Reverse();

        // Act
        var result = await GetAsync<List<PolicyHistoryItemData>>(HistoryUrl(lot.Id), manager);

        // Assert
        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        var items = result.Data!;
        items.Should().HaveCount(IParkingPolicyRepository.MaxHistoryEntries);
        items.Select(x => x.VersionNumber).Should().Equal(expectedNumbers);
        items[0].Status.Should().Be("Published");
        items[0].SupersededAt.Should().BeNull();
        items.Skip(1).Should().OnlyContain(x => x.Status == "Superseded" && x.SupersededAt != null);
        items.Should().OnlyContain(x => x.ClauseCount == ClauseCountOf(x.VersionNumber) && x.AcceptanceCount == 0);
        items.Should().OnlyContain(x => x.Title == $"Nội quy v{x.VersionNumber}");
        result.Body.Should().MatchRegex("\"publishedAt\":\"[^\"]+Z\"");
        result.Body.Should().MatchRegex("\"supersededAt\":\"[^\"]+Z\"");
    }

    /// <summary>
    /// The repository reads the history in exactly one SQL statement and ClausesJson is only fed to OPENJSON,
    /// never selected. The statement is printed to the test output.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task History_RunsOneStatement_WithoutSelectingClausesJson()
    {
        // Arrange
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        await SeedVersionsAsync(lot.Id, manager.UserId);
        var recorder = new CommandRecorder();
        var options = new DbContextOptionsBuilder<ParkingDbContext>()
            .UseSqlServer(ParkingApiFactory.TestConnectionString)
            .AddInterceptors(recorder)
            .Options;
        await using var db = new ParkingDbContext(options);
        var repository = new ParkingPolicyRepository(db);

        // Act
        var history = await repository.GetPublishedHistoryAsync(lot.Id);

        // Assert
        history.Should().HaveCount(IParkingPolicyRepository.MaxHistoryEntries);
        history[0].VersionNumber.Should().Be(SeededVersions);
        recorder.Commands.Should().ContainSingle();
        var sql = recorder.Commands[0];
        _output.WriteLine(sql);
        sql.Should().Contain("OPENJSON(v.ClausesJson)");
        Regex.Matches(sql, "ClausesJson").Should().HaveCount(1, "ClausesJson may only appear inside OPENJSON");
        sql.Should().Contain("SELECT TOP (@p0)");
    }

    /// <summary>Records the text of every reader command run by a context.</summary>
    private sealed class CommandRecorder : DbCommandInterceptor
    {
        /// <summary>Command texts in execution order.</summary>
        public List<string> Commands { get; } = [];

        /// <summary>
        /// Records a synchronous reader command.
        /// </summary>
        /// <param name="command">The command about to run.</param>
        /// <param name="eventData">EF event data.</param>
        /// <param name="result">Current interception result.</param>
        /// <returns>The unchanged result.</returns>
        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Commands.Add(command.CommandText);
            return result;
        }

        /// <summary>
        /// Records an asynchronous reader command.
        /// </summary>
        /// <param name="command">The command about to run.</param>
        /// <param name="eventData">EF event data.</param>
        /// <param name="result">Current interception result.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The unchanged result.</returns>
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
