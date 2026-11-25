using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartParking.Payment.Persistence.Context;

namespace SmartParking.Payment.Persistence.Repositories;

/// <summary>
/// Provides concurrency-safe sequence number allocation against SQL Server sequences
/// with a synchronized fallback for non-relational (InMemory) test providers.
/// </summary>
internal static class SequenceHelper
{
    private static readonly HashSet<string> AllowedSequences = new(StringComparer.Ordinal)
    {
        "VatInvoiceNumberSeq",
        "PaymentReceiptNumberSeq"
    };

    /// <summary>
    /// Allocates the next integer value from a SQL Server sequence in the <c>dbo</c> schema,
    /// or invokes <paramref name="inMemoryFallback"/> when using a non-relational provider.
    /// </summary>
    /// <param name="context">Active database context.</param>
    /// <param name="sequenceName">Whitelisted SQL Server sequence name.</param>
    /// <param name="inMemoryFallback">Fallback query used under InMemory EF providers.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The next positive sequence integer.</returns>
    public static async Task<int> GetNextSequenceAsync(
        PaymentDbContext context,
        string sequenceName,
        Func<Task<int>> inMemoryFallback,
        CancellationToken cancellationToken)
    {
        if (!AllowedSequences.Contains(sequenceName))
        {
            throw new ArgumentException($"Unsupported sequence '{sequenceName}'.", nameof(sequenceName));
        }

        if (!context.Database.IsRelational())
        {
            return await inMemoryFallback();
        }

        var connection = context.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT NEXT VALUE FOR [dbo].[{sequenceName}]";
            command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            var scalar = await command.ExecuteScalarAsync(cancellationToken);
            return Convert.ToInt32(scalar);
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }
}
