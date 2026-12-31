using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// ask feefdc1b: a list read inside a transaction that finds nothing answers an empty list, never a None, as the same read does outside one.
/// A transaction's read does not pass through ConnectionBase, so DataGatewayService's transaction answers it itself.
/// </summary>
public sealed class DataGatewayServiceTransactionListReadTests
{
    private readonly DataGatewayServiceTransactionStandIns _standIns = new();

    private static IDataCommand Command() => new Mock<IDataCommand>(MockBehavior.Strict).Object;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AListReadInATransactionThatFindsNothingAnswersAnEmptyList()
    {
        _standIns.Transaction
            .Setup(t => t.Execute<IEnumerable<string>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<string>>.NoValue());
        var scope = (await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();

        var rows = await scope.Execute<IEnumerable<string>>(Command(), DataGatewayServiceTransactionStandIns.Target, TestContext.Current.CancellationToken);

        rows.IsSuccess.ShouldBeTrue(rows.CurrentMessage);
        rows.ShouldHaveSucceeded().ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASingleReadInATransactionThatFindsNothingKeepsItsNone()
    {
        _standIns.Transaction
            .Setup(t => t.Execute<object>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<object>.NoValue());
        var scope = (await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();

        (await scope.Execute<object>(Command(), DataGatewayServiceTransactionStandIns.Target, TestContext.Current.CancellationToken)).IsNone.ShouldBeTrue();
    }

    // FDW-10131: it answered DATA-71009 (502, "failed to begin transaction") for a transaction that had begun and ended.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task ACommandSentAfterTheTransactionEndedIsAConflict()
    {
        _standIns.Transaction.Setup(t => t.DisposeAsync()).Returns(ValueTask.CompletedTask);
        var scope = (await _standIns.Gateway().BeginTransaction(DataGatewayServiceTransactionStandIns.Store, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();
        await scope.DisposeAsync();
        var command = new Mock<IDataCommand>(MockBehavior.Strict);
        command.SetupGet(c => c.CommandType).Returns("Query");

        var sent = await scope.Execute<object>(command.Object, DataGatewayServiceTransactionStandIns.Target, TestContext.Current.CancellationToken);

        sent.FailureResultCode().ShouldBe(41764);
        sent.CurrentMessage.ShouldNotBeNull().ShouldContain("'Query'");
    }

    // FDW-10131: the gateways refuse a missing container themselves, so the transaction's own check is reached only with a resolver that answers none.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task ACommandWhoseContainerIsNotDeclaredIsAConfigurationFailure()
    {
        _standIns.Transaction.Setup(t => t.DisposeAsync()).Returns(ValueTask.CompletedTask);
        await using var scope = new DataGatewayTransaction(
            _standIns.Transaction.Object,
            DataGatewayServiceTransactionStandIns.Store,
            (_, _, _) => Task.FromResult(Result<IDataContainer>.NoValue()),
            NullLogger<DataGatewayTransaction>.Instance);

        var sent = await scope.Execute<object>(Command(), DataGatewayServiceTransactionStandIns.Target, TestContext.Current.CancellationToken);

        sent.FailureResultCode().ShouldBe(61964);
        sent.CurrentMessage.ShouldNotBeNull().ShouldContain("'Orders'");
    }
}
