using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Identity.Application.Common.Behaviors;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Common.Interfaces.Persistence;

namespace SmartParking.Identity.Tests.UnitTests.Application.Common;

public class TransactionBehaviorTests
{
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ILogger<TransactionBehavior<TestCommand, string>>> _commandLoggerMock = new();
    private readonly Mock<ILogger<TransactionBehavior<TestTransactionalCommand, string>>> _transactionalLoggerMock = new();
    private readonly Mock<ILogger<TransactionBehavior<TestQuery, string>>> _queryLoggerMock = new();

    public record TestCommand() : IRequest<string>;
    public record TestTransactionalCommand() : IRequest<string>, ITransactionalCommand;
    public record TestQuery() : IRequest<string>;

    [Fact]
    public async Task Handle_WhenRequestIsCommand_AndExecutionSucceeds_ShouldBeginAndCommitTransaction()
    {
        _unitOfWorkMock.Setup(u => u.HasActiveTransaction).Returns(false);
        var behavior = new TransactionBehavior<TestCommand, string>(_unitOfWorkMock.Object, _commandLoggerMock.Object);

        var executed = false;
        RequestHandlerDelegate<string> next = (ct) =>
        {
            executed = true;
            return Task.FromResult("Success");
        };

        var result = await behavior.Handle(new TestCommand(), next, CancellationToken.None);

        result.Should().Be("Success");
        executed.Should().BeTrue();
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenRequestIsTransactionalCommand_AndExecutionSucceeds_ShouldBeginAndCommit()
    {
        _unitOfWorkMock.Setup(u => u.HasActiveTransaction).Returns(false);
        var behavior = new TransactionBehavior<TestTransactionalCommand, string>(_unitOfWorkMock.Object, _transactionalLoggerMock.Object);

        RequestHandlerDelegate<string> next = (ct) => Task.FromResult("OK");

        var result = await behavior.Handle(new TestTransactionalCommand(), next, CancellationToken.None);

        result.Should().Be("OK");
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenExecutionFails_ShouldRollbackAndRethrowException()
    {
        _unitOfWorkMock.Setup(u => u.HasActiveTransaction).Returns(false);
        var behavior = new TransactionBehavior<TestCommand, string>(_unitOfWorkMock.Object, _commandLoggerMock.Object);

        var expectedException = new InvalidOperationException("Database constraint failure");
        RequestHandlerDelegate<string> next = (ct) => throw expectedException;

        var act = () => behavior.Handle(new TestCommand(), next, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Database constraint failure");

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenRequestIsQuery_ShouldNotBeginTransaction()
    {
        _unitOfWorkMock.Setup(u => u.HasActiveTransaction).Returns(false);
        var behavior = new TransactionBehavior<TestQuery, string>(_unitOfWorkMock.Object, _queryLoggerMock.Object);

        RequestHandlerDelegate<string> next = (ct) => Task.FromResult("QueryResult");

        var result = await behavior.Handle(new TestQuery(), next, CancellationToken.None);

        result.Should().Be("QueryResult");
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenTransactionAlreadyActive_ShouldNotNestTransaction()
    {
        _unitOfWorkMock.Setup(u => u.HasActiveTransaction).Returns(true);
        var behavior = new TransactionBehavior<TestCommand, string>(_unitOfWorkMock.Object, _commandLoggerMock.Object);

        RequestHandlerDelegate<string> next = (ct) => Task.FromResult("NestedResult");

        var result = await behavior.Handle(new TestCommand(), next, CancellationToken.None);

        result.Should().Be("NestedResult");
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
