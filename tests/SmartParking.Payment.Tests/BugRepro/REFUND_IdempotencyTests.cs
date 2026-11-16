// Bug REFUND-IDEM (PE condition): the same refund reference must credit the wallet once.
// Expected: WalletTransactions has a unique index on (ReferenceId, TransactionType) so a duplicate Refund row cannot be saved.
// Owner must change: WalletTransactionConfiguration.cs:36-47 (ReferenceId index is non-unique today) + a migration. Owner: Payment team.
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "REFUND-IDEM")]
public class REFUND_IdempotencyTests
{
    [Fact]
    public void WalletTransactionModel_ShouldHaveUniqueIndexOnReferenceIdAndType()
    {
        // Arrange
        using var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>()
            .UseSqlServer("Server=.;Database=BugRepro;Trusted_Connection=True;TrustServerCertificate=true;").Options);

        // Act
        var entity = db.Model.FindEntityType(typeof(WalletTransaction))!;
        var unique = entity.GetIndexes().Where(i => i.IsUnique)
            .Select(i => string.Join(",", i.Properties.Select(p => p.Name))).ToList();

        // Assert
        unique.Should().Contain(
            s => s.Contains(nameof(WalletTransaction.ReferenceId)) && s.Contains(nameof(WalletTransaction.TransactionType)),
            "REFUND-IDEM: no unique (ReferenceId, TransactionType) index, so a second refund with the same reference is accepted");
    }
}
