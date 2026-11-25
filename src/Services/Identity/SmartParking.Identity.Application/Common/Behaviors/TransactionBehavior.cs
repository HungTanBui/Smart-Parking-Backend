using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Common.Interfaces.Persistence;

namespace SmartParking.Identity.Application.Common.Behaviors;

/// <summary>
/// Pipeline behavior providing declarative transaction boundary management similar to Spring Boot's @Transactional.
/// Wraps command execution in an isolated database transaction. If any failure or exception occurs,
/// the transaction is rolled back immediately, ensuring no partial or corrupted data remains in the database.
/// </summary>
public sealed class TransactionBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<TransactionBehavior<TRequest, TResponse>> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TransactionBehavior{TRequest, TResponse}"/> class.
    /// </summary>
    /// <param name="unitOfWork">The unit of work managing database transactions.</param>
    /// <param name="logger">The logger for diagnostic output.</param>
    public TransactionBehavior(
        IUnitOfWork unitOfWork,
        ILogger<TransactionBehavior<TRequest, TResponse>> logger)
    {
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    /// <summary>
    /// Handles transaction lifecycle around the next delegate execution, rolling back on exception.
    /// </summary>
    /// <param name="request">The incoming command request.</param>
    /// <param name="next">The next handler delegate in the MediatR pipeline.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The response produced by the pipeline.</returns>
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        var isCommand = request is ITransactionalCommand || requestName.EndsWith("Command", StringComparison.OrdinalIgnoreCase);

        // Do not nest transactions if one is already active, or if this is a query
        if (!isCommand || _unitOfWork.HasActiveTransaction)
        {
            return await next(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            _logger.LogInformation("Beginning transaction for {CommandName}", requestName);
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var response = await next(cancellationToken).ConfigureAwait(false);

            await _unitOfWork.CommitTransactionAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Committed transaction for {CommandName}", requestName);

            return response;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Rolling back database transaction for {CommandName} due to unhandled error: {ErrorMessage}", requestName, ex.Message);
            await _unitOfWork.RollbackTransactionAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }
}
