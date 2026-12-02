using System.Collections.Concurrent;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Persistence.Context;

namespace SmartParking.Booking.Persistence.Concurrency;

/// <summary>
/// Serializes lot-level monthly subscription quota checks and inserts using both an in-process per-lot semaphore
/// and a SQL Server transaction-scoped <c>sp_getapplock</c> exclusive lock when backed by a relational provider.
/// </summary>
public sealed class SqlSubscriptionQuotaLock : ISubscriptionQuotaLock
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> ProcessLotLocks = new();
    private const int LockTimeoutMilliseconds = 5000;

    private readonly BookingDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="SqlSubscriptionQuotaLock"/>.
    /// </summary>
    /// <param name="context">Booking database context.</param>
    public SqlSubscriptionQuotaLock(BookingDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc/>
    public async Task<T> ExecuteWithLotLockAsync<T>(
        Guid parkingLotId,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        var semaphore = ProcessLotLocks.GetOrAdd(parkingLotId, static _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(cancellationToken);
        try
        {
            if (!_context.Database.IsRelational() || _context.Database.CurrentTransaction != null)
            {
                return await action(cancellationToken);
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            await AcquireSqlAppLockAsync(parkingLotId, cancellationToken);
            var result = await action(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        finally
        {
            semaphore.Release();
        }
    }

    private async Task AcquireSqlAppLockAsync(Guid parkingLotId, CancellationToken cancellationToken)
    {
        var connection = _context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var cmd = connection.CreateCommand();
        cmd.Transaction = _context.Database.CurrentTransaction?.GetDbTransaction();
        cmd.CommandText = """
            DECLARE @result INT;
            EXEC @result = sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = @timeout;
            SELECT @result;
            """;

        var resourceParam = cmd.CreateParameter();
        resourceParam.ParameterName = "@resource";
        resourceParam.DbType = DbType.String;
        resourceParam.Size = 255;
        resourceParam.Value = $"subscription:lot:{parkingLotId:N}";
        cmd.Parameters.Add(resourceParam);

        var timeoutParam = cmd.CreateParameter();
        timeoutParam.ParameterName = "@timeout";
        timeoutParam.DbType = DbType.Int32;
        timeoutParam.Value = LockTimeoutMilliseconds;
        cmd.Parameters.Add(timeoutParam);

        var scalar = await cmd.ExecuteScalarAsync(cancellationToken);
        var lockResult = scalar != null && scalar != DBNull.Value ? Convert.ToInt32(scalar) : -999;
        if (lockResult < 0)
        {
            throw new ConflictException(
                ErrorCodes.MSG_RANDOM_QUOTA_EXCEEDED,
                ErrorCodes.CODE_RANDOM_QUOTA_EXCEEDED);
        }
    }
}
