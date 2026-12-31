using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7096: a cancel answered while DataGatewayService opens a transaction, or while a command in an open transaction runs, comes back to the caller as that
/// cancel: not ConnectionRetrievalFailed or BeginTransactionFailed (FDW-7031), not a container that could not be resolved, and the connection is not
/// blamed. A cancelled step asks nothing after it.
/// </summary>
public sealed class DataGatewayServiceTransactionCancelTests
{
    private readonly DataGatewayServiceTransactionStandIns _standIns = new();

    private static IDataCommand Command() => new Mock<IDataCommand>(MockBehavior.Strict).Object;

    [Fact]
    public async Task ATransactionWhoseStoreReadWasCancelledPassesTheCancelUpAndAsksForNoConnection()
    {
        _standIns.Stores.Setup(s => s.GetReference(DataGatewayServiceTransactionStandIns.Store, It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<DataStoreReference>());

        Cancels.ShouldBeTheCancel((await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).WithoutValue());
        _standIns.Connections.Verify(c => c.Get<IDataConnection>(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ATransactionWhoseConnectionLookupWasCancelledPassesTheCancelUp()
    {
        _standIns.Connections.Setup(c => c.Get<IDataConnection>(DataGatewayServiceTransactionStandIns.Store, It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IDataConnection>());

        Cancels.ShouldBeTheCancel((await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).WithoutValue());
        _standIns.Connection.Verify(c => c.BeginTransaction(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ATransactionTheConnectionCancelledBeginningPassesTheCancelUp()
    {
        _standIns.Connection.Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IDataConnectionTransaction>());

        Cancels.ShouldBeTheCancel((await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).WithoutValue());
    }

    [Fact]
    public async Task ACommandInATransactionWhoseContainerReadWasCancelledPassesTheCancelUpAndRunsNothing()
    {
        _standIns.Stores.Setup(s => s.Get(DataGatewayServiceTransactionStandIns.Store, "dbo", "Orders", It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IDataContainer>());
        var scope = (await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();

        Cancels.ShouldBeTheCancel((await scope.Execute<int>(Command(), DataGatewayServiceTransactionStandIns.Target, TestContext.Current.CancellationToken)).WithoutValue());
        _standIns.Transaction.Verify(t => t.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ACommandTheTransactionCancelledPassesTheCancelUp()
    {
        _standIns.Transaction
            .Setup(t => t.Execute<object>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancels.Of<object>());
        var scope = (await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();

        Cancels.ShouldBeTheCancel(await scope.Execute(Command(), DataGatewayServiceTransactionStandIns.Target, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ACancelledCommitPassesTheCancelUp()
    {
        _standIns.Transaction.Setup(t => t.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Plain());
        var scope = (await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();

        Cancels.ShouldBeTheCancel(await scope.Commit(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ACancelledRollbackPassesTheCancelUp()
    {
        _standIns.Transaction.Setup(t => t.Rollback(It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Plain());
        var scope = (await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();

        Cancels.ShouldBeTheCancel(await scope.Rollback(TestContext.Current.CancellationToken));
    }
}
