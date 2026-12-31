using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.UnitOfWork;

namespace Fdw.Services.Connections.Abstractions.Tests;

/// <summary>
/// FDW-7025: a cancel that reaches the unit of work (from the transaction it begins, the step it runs or the commit) comes back to its caller as that cancel: not a
/// failure of the unit, and not a success. Every stand-in is strict about what a cancelled call may touch.
/// </summary>
public sealed class DataUnitOfWorkCancelTests
{
    private static Result<T> Cancel<T>() => Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static UnitOfWorkStep Step()
    {
        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Test");
        return new UnitOfWorkStep(command.Object, new Mock<IDataContainer>().Object);
    }

    private static ITransactionalDataConnection ConnectionWhoseBeginIsCancelled()
    {
        var connection = new Mock<ITransactionalDataConnection>(MockBehavior.Strict);
        connection.Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>())).ReturnsAsync(Cancel<IDataConnectionTransaction>());
        return connection.Object;
    }

    private static ITransactionalDataConnection ConnectionWhoseCommitIsCancelled()
    {
        var transaction = new Mock<IDataConnectionTransaction>();
        transaction
            .Setup(t => t.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Succeeded(1));
        transaction.Setup(t => t.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());
        var connection = new Mock<ITransactionalDataConnection>(MockBehavior.Strict);
        connection.Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnectionTransaction>.Succeeded(transaction.Object));
        return connection.Object;
    }

    private static void ShouldBeTheCancel(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.IsSuccess.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task RunPassesUpACancelledBegin() =>
        ShouldBeTheCancel((await new DataUnitOfWork().Run(ConnectionWhoseBeginIsCancelled(), [Step()], TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task RunPassesUpACancelledCommit() =>
        ShouldBeTheCancel((await new DataUnitOfWork().Run(ConnectionWhoseCommitIsCancelled(), [Step()], TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task RunEachPassesUpACancelledBegin() =>
        ShouldBeTheCancel((await new DataUnitOfWork().RunEach(ConnectionWhoseBeginIsCancelled(), [Step()], TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task RunAnsweringPassesUpACancelledBegin() =>
        ShouldBeTheCancel((await new DataUnitOfWork().RunAnswering(ConnectionWhoseBeginIsCancelled(), [Step()], TestContext.Current.CancellationToken)).WithoutValue());
}
