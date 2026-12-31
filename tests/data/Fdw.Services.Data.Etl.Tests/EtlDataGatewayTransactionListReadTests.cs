using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.Etl.Tests;

/// <summary>
/// ask feefdc1b: a list read inside a transaction that finds nothing answers an empty list, never a None, as the same read does outside one.
/// A transaction's read does not pass through ConnectionBase, so EtlDataGateway's transaction answers it itself.
/// </summary>
public sealed class EtlDataGatewayTransactionListReadTests
{
    private readonly EtlDataGatewayTransactionStandIns _standIns = new();

    private static IDataCommand Command() => new Mock<IDataCommand>(MockBehavior.Strict).Object;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AListReadInATransactionThatFindsNothingAnswersAnEmptyList()
    {
        _standIns.Transaction
            .Setup(t => t.Execute<IEnumerable<string>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<string>>.NoValue());
        var scope = (await _standIns.Gateway().BeginTransaction(EtlDataGatewayTransactionStandIns.Store, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();

        var rows = await scope.Execute<IEnumerable<string>>(Command(), EtlDataGatewayTransactionStandIns.Target, TestContext.Current.CancellationToken);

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
        var scope = (await _standIns.Gateway().BeginTransaction(EtlDataGatewayTransactionStandIns.Store, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();

        (await scope.Execute<object>(Command(), EtlDataGatewayTransactionStandIns.Target, TestContext.Current.CancellationToken)).IsNone.ShouldBeTrue();
    }
}
