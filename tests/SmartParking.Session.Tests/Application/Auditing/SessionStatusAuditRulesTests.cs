using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Persistence;
using SmartParking.Session.Persistence.Context;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Session.Tests.Application.Auditing;

public class SessionStatusAuditRulesTests
{
    // The change tracker never opens a connection, so a placeholder SQL Server string is enough.
    private const string NoConnection = "Server=127.0.0.1,1;Database=none;Trusted_Connection=True;TrustServerCertificate=true";

    /// <summary>
    /// Builds a service provider configured with Session persistence and audit trail registration.
    /// </summary>
    /// <returns>The built <see cref="ServiceProvider"/>.</returns>
    private static ServiceProvider BuildProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:SessionDb"] = NoConnection })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSessionPersistence(configuration);
        services.AddAuditTrail<SessionDbContext>();
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Parses the serialized JSON diff stored on an audit log row.
    /// </summary>
    /// <param name="row">The audit log row.</param>
    /// <returns>The root JSON element of <see cref="AuditLog.Changes"/>.</returns>
    private static JsonElement ParseChanges(AuditLog row) => JsonDocument.Parse(row.Changes!).RootElement;

    /// <summary>
    /// Verifies that Session persistence attaches <see cref="StatusAuditInterceptor"/> when the audit context is registered.
    /// </summary>
    [Fact]
    public void Session_persistence_attaches_the_interceptor_when_the_audit_context_is_registered()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        // Act
        var db = scope.ServiceProvider.GetRequiredService<SessionDbContext>();
        var interceptors = db.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()!.Interceptors;

        // Assert
        interceptors.Should().ContainSingle(i => i is StatusAuditInterceptor);
    }

    /// <summary>
    /// Verifies the ParkingSession status audit rule captures action, entity id, lot id, details, and masked plate.
    /// </summary>
    [Fact]
    public void ParkingSession_rule_audits_creation_with_lot_and_masked_plate()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SessionDbContext>();
        var interceptor = scope.ServiceProvider.GetRequiredService<StatusAuditInterceptor>();
        var lotId = Guid.NewGuid();
        var rawPlate = "51K-882.99";
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: lotId,
            slotId: Guid.NewGuid(),
            slotCode: "G-A01",
            entryLicensePlate: rawPlate,
            entryFullImagePath: "sessions/test/full.jpg",
            entryCroppedPlatePath: "sessions/test/plate.jpg",
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default);
        db.Add(session);

        // Act
        var rows = interceptor.Collect(db);

        // Assert
        var row = rows.Should().ContainSingle().Subject;
        row.Module.Should().Be(AuditModules.Session);
        row.Action.Should().Be(AuditActions.SessionStatusChange);
        row.EntityType.Should().Be(nameof(ParkingSession));
        row.EntityId.Should().Be(session.Id.ToString());
        row.LotId.Should().Be(lotId);
        row.Changes.Should().NotContain(rawPlate);

        var changes = ParseChanges(row);
        changes.GetProperty("before").ValueKind.Should().Be(JsonValueKind.Null);
        var after = changes.GetProperty("after");
        after.GetProperty("status").GetString().Should().Be(nameof(ParkingSessionStatus.Active));
        var details = after.GetProperty("details");
        details.GetProperty("sessionCode").GetString().Should().Be(session.SessionCode);
        details.GetProperty("plate").GetString().Should().Be(PiiMask.Plate(rawPlate));
        details.GetProperty("slotCode").GetString().Should().Be("G-A01");
        details.GetProperty("totalFeeVnd").GetInt64().Should().Be(0L);
        details.GetProperty("checkoutPaymentStatus").ValueKind.Should().Be(JsonValueKind.Null);
    }
}
