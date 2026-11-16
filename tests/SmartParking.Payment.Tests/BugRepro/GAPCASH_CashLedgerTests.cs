// Feature gap GAP-CASH: staff/manager must be able to record a cash payment into the Payment ledger exactly once.
// Expected: a record-cash command exists in Payment.Application and PaymentTransactions has a filtered unique index
// on (OrderReferenceId, PaymentType) for successful payments. PaymentMethod.Cash (PaymentMethod.cs:16) is unused today.
// Owner must change: new command under Payment.Application/Features/Payments + PaymentTransactionConfiguration.cs:28-31. Owner: Payment team.
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "GAP-CASH")]
public class GAPCASH_CashLedgerTests
{
    [Fact]
    public void PaymentApplication_ShouldExposeRecordCashPaymentCommand()
    {
        // Arrange
        var assembly = typeof(SmartParking.Payment.Application.Common.Interfaces.IBookingServiceGateway).Assembly;

        // Act
        var found = assembly.GetTypes().Where(t => t.Name.Contains("Cash", StringComparison.OrdinalIgnoreCase)
            && t.Name.EndsWith("Command", StringComparison.Ordinal)).ToList();

        // Assert
        found.Should().NotBeEmpty("GAP-CASH: Payment has no command to record a cash payment (expected e.g. RecordCashPaymentCommand)");
    }

    [Fact]
    public void PaymentTransactionModel_ShouldHaveFilteredUniqueIndexSoCashCannotBeRecordedTwice()
    {
        // Arrange
        using var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>()
            .UseSqlServer("Server=.;Database=BugRepro;Trusted_Connection=True;TrustServerCertificate=true;").Options);

        // Act
        var entity = db.Model.FindEntityType(typeof(PaymentTransaction))!;
        var match = entity.GetIndexes().Where(i => i.IsUnique && i.GetFilter() != null
            && i.Properties.Any(p => p.Name == nameof(PaymentTransaction.OrderReferenceId))
            && i.Properties.Any(p => p.Name == nameof(PaymentTransaction.PaymentType))).ToList();

        // Assert
        match.Should().NotBeEmpty("GAP-CASH: no filtered unique index on (OrderReferenceId, PaymentType) for successful payments");
    }
}
