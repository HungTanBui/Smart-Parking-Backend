using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Persistence;
using SmartParking.Booking.Persistence.Context;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Booking.Tests.UnitTests.Auditing;

public class BookingStatusAuditRulesTests
{
    // The change tracker never opens a connection, so a placeholder SQL Server string is enough.
    private const string NoConnection = "Server=127.0.0.1,1;Database=none;Trusted_Connection=True;TrustServerCertificate=true";

    /// <summary>
    /// Builds a service provider configured with Booking persistence and audit trail registration.
    /// </summary>
    /// <returns>The built <see cref="ServiceProvider"/>.</returns>
    private static ServiceProvider BuildProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:BookingDb"] = NoConnection })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddBookingPersistence(configuration);
        services.AddAuditTrail<BookingDbContext>();
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Parses the serialized JSON diff stored on an audit log row.
    /// </summary>
    /// <param name="row">The audit log row.</param>
    /// <returns>The root JSON element of <see cref="AuditLog.Changes"/>.</returns>
    private static JsonElement ParseChanges(AuditLog row) => JsonDocument.Parse(row.Changes!).RootElement;

    /// <summary>
    /// Verifies that Booking persistence attaches <see cref="StatusAuditInterceptor"/> when the audit context is registered.
    /// </summary>
    [Fact]
    public void Booking_persistence_attaches_the_interceptor_when_the_audit_context_is_registered()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        // Act
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var interceptors = db.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()!.Interceptors;

        // Assert
        interceptors.Should().ContainSingle(i => i is StatusAuditInterceptor);
    }

    /// <summary>
    /// Verifies the Reservation status audit rule captures action, entity id, lot id, details, and masked plate.
    /// </summary>
    [Fact]
    public void Reservation_rule_audits_creation_with_lot_and_masked_plate()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var interceptor = scope.ServiceProvider.GetRequiredService<StatusAuditInterceptor>();
        var lotId = Guid.NewGuid();
        var rawPlate = "51A-12345";
        var now = DateTime.UtcNow;
        var reservation = Reservation.CreatePending(
            parkingLotId: lotId,
            floorId: Guid.NewGuid(),
            zoneId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "A-01",
            userId: Guid.NewGuid(),
            plateNumber: rawPlate,
            vehicleType: "car4",
            startTime: now.AddHours(1),
            endTime: now.AddHours(3),
            totalAmount: 50_000L);
        db.Add(reservation);

        // Act
        var rows = interceptor.Collect(db);

        // Assert
        var row = rows.Should().ContainSingle().Subject;
        row.Module.Should().Be(AuditModules.Booking);
        row.Action.Should().Be(AuditActions.ReservationStatusChange);
        row.EntityType.Should().Be(nameof(Reservation));
        row.EntityId.Should().Be(reservation.Id.ToString());
        row.LotId.Should().Be(lotId);
        row.Changes.Should().NotContain(rawPlate);

        var changes = ParseChanges(row);
        changes.GetProperty("before").ValueKind.Should().Be(JsonValueKind.Null);
        var after = changes.GetProperty("after");
        after.GetProperty("status").GetString().Should().Be(nameof(ReservationStatus.Pending));
        var details = after.GetProperty("details");
        details.GetProperty("reservationCode").GetString().Should().Be(reservation.ReservationCode);
        details.GetProperty("plate").GetString().Should().Be(PiiMask.Plate(rawPlate));
        details.GetProperty("slotCode").GetString().Should().Be("A-01");
        details.GetProperty("totalAmount").GetInt64().Should().Be(50_000L);
        details.GetProperty("cancellationRefundPercent").ValueKind.Should().Be(JsonValueKind.Null);
    }

    /// <summary>
    /// Verifies the MonthlySubscription status audit rule captures action, entity id, lot id, details, and masked plate.
    /// </summary>
    [Fact]
    public void MonthlySubscription_rule_audits_creation_with_lot_and_masked_plate()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var interceptor = scope.ServiceProvider.GetRequiredService<StatusAuditInterceptor>();
        var lotId = Guid.NewGuid();
        var rawPlate = "51G-98765";
        var (subscription, initialOrder) = MonthlySubscription.CreatePending(
            userId: Guid.NewGuid(),
            parkingLotId: lotId,
            parkingLotName: "Lot A",
            planType: SubscriptionPlanType.Random,
            floorId: null,
            zoneId: null,
            slotId: null,
            slotCode: null,
            plateNumber: rawPlate,
            vehicleType: "car4",
            startDateUtc: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            months: 2,
            monthlyFee: 1_500_000L);
        db.Add(subscription);
        // CreatePending attaches the initial order to the navigation collection so db.Add tracks both; detach its Added state to test the subscription rule alone.
        db.Entry(initialOrder).State = EntityState.Unchanged;

        // Act
        var rows = interceptor.Collect(db);

        // Assert
        var row = rows.Should().ContainSingle().Subject;
        row.Module.Should().Be(AuditModules.Booking);
        row.Action.Should().Be(AuditActions.SubscriptionStatusChange);
        row.EntityType.Should().Be(nameof(MonthlySubscription));
        row.EntityId.Should().Be(subscription.Id.ToString());
        row.LotId.Should().Be(lotId);
        row.Changes.Should().NotContain(rawPlate);

        var changes = ParseChanges(row);
        changes.GetProperty("before").ValueKind.Should().Be(JsonValueKind.Null);
        var after = changes.GetProperty("after");
        after.GetProperty("status").GetString().Should().Be(nameof(SubscriptionStatus.Pending));
        var details = after.GetProperty("details");
        details.GetProperty("subscriptionCode").GetString().Should().Be(subscription.SubscriptionCode);
        details.GetProperty("plate").GetString().Should().Be(PiiMask.Plate(rawPlate));
        details.GetProperty("planType").GetInt32().Should().Be((int)SubscriptionPlanType.Random);
        details.GetProperty("totalAmount").GetInt64().Should().Be(3_000_000L);
        details.GetProperty("endDate").GetDateTime().Should().Be(subscription.EndDate);
        details.GetProperty("cancellationRefundPercent").ValueKind.Should().Be(JsonValueKind.Null);
    }

    /// <summary>
    /// Verifies the SubscriptionOrder status audit rule captures action, entity id, null lot when parent is not loaded, and details.
    /// </summary>
    [Fact]
    public void SubscriptionOrder_rule_audits_creation_with_expected_details_and_null_lot()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var interceptor = scope.ServiceProvider.GetRequiredService<StatusAuditInterceptor>();
        var subscriptionId = Guid.NewGuid();
        var order = SubscriptionOrder.CreatePending(
            monthlySubscriptionId: subscriptionId,
            userId: Guid.NewGuid(),
            orderType: SubscriptionOrderType.Registration,
            months: 3,
            unitMonthlyFee: 1_500_000L,
            amount: 4_500_000L,
            newEndDateUtc: new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            holdExpiresAtUtc: DateTime.UtcNow.AddMinutes(15));
        db.Add(order);

        // Act
        var rows = interceptor.Collect(db);

        // Assert
        var row = rows.Should().ContainSingle().Subject;
        row.Module.Should().Be(AuditModules.Booking);
        row.Action.Should().Be(AuditActions.SubscriptionOrderStatusChange);
        row.EntityType.Should().Be(nameof(SubscriptionOrder));
        row.EntityId.Should().Be(order.Id.ToString());
        row.LotId.Should().BeNull();

        var changes = ParseChanges(row);
        changes.GetProperty("before").ValueKind.Should().Be(JsonValueKind.Null);
        var after = changes.GetProperty("after");
        after.GetProperty("status").GetString().Should().Be(nameof(SubscriptionOrderStatus.Pending));
        var details = after.GetProperty("details");
        details.GetProperty("orderCode").GetString().Should().Be(order.OrderCode);
        details.GetProperty("orderType").GetInt32().Should().Be((int)SubscriptionOrderType.Registration);
        details.GetProperty("months").GetInt32().Should().Be(3);
        details.GetProperty("amount").GetInt64().Should().Be(4_500_000L);
        details.GetProperty("monthlySubscriptionId").GetGuid().Should().Be(subscriptionId);
    }
}
