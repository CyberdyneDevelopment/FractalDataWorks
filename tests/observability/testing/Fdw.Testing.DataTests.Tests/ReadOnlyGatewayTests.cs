using Fdw.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Moq;

namespace Fdw.Testing.DataTests.Tests;

/// <summary>FDW-9688: a test that would write is refused before its command reaches the data gateway.</summary>
public sealed class ReadOnlyGatewayTests
{
    private static readonly DataSetTarget Orders = new("Orders");
    private static readonly DataStoreTarget OrdersTable = new("S", "dbo", "Orders");

    // Strict and with no setup but the reads below: a command that got through would throw.
    private readonly Mock<IDataGateway> _gateway = new(MockBehavior.Strict);

    [Fact]
    public Task AnInsertIsRefusedOnEveryRoute() =>
        IsRefusedOnEveryRoute(new InsertCommand<Dictionary<string, object?>>(new Dictionary<string, object?>(StringComparer.Ordinal)));

    [Fact]
    public Task AnUpdateIsRefusedOnEveryRoute() =>
        IsRefusedOnEveryRoute(new UpdateCommand<Dictionary<string, object?>>(new Dictionary<string, object?>(StringComparer.Ordinal)));

    [Fact]
    public Task ADeleteIsRefusedOnEveryRoute() => IsRefusedOnEveryRoute(new DeleteCommand());

    // A script, or a command kind added later: nothing marks it as a write.
    [Fact]
    public Task ACommandOfAnyOtherKindIsRefusedOnEveryRoute() => IsRefusedOnEveryRoute(Mock.Of<IDataCommand>());

    private async Task IsRefusedOnEveryRoute(IDataCommand command)
    {
        var gateway = Given();
        var token = TestContext.Current.CancellationToken;

        Refused(await gateway.Execute<int>(command, Orders, token), "the data set 'Orders'");
        Refused(await gateway.OpenRecordSource(command, Orders, token), "the data set 'Orders'");
        Refused(await gateway.Execute<int>(command, OrdersTable, token), "the container 'S/dbo/Orders'");
        Refused(await gateway.Execute<int>(command, OrdersTable, useCache: false, token), "the container 'S/dbo/Orders'");
        Refused(await gateway.OpenRecordSource(command, OrdersTable, token), "the container 'S/dbo/Orders'");
        Refused(await gateway.Execute<int>((IGenericCommand)command, token), "the data gateway");
        Refused(await gateway.Execute((IGenericCommand)command, token), "the data gateway");
    }

    [Fact]
    public async Task ATransactionAndAVectorizedCommandAreRefused()
    {
        var gateway = Given();

        Refused(await gateway.BeginTransaction("Warehouse", TestContext.Current.CancellationToken), "the connection 'Warehouse'");
        Refused(
            await gateway.Execute(Mock.Of<IVectorizedDataCommand<int>>(), OrdersTable, TestContext.Current.CancellationToken),
            "the container 'S/dbo/Orders'");
    }

    [Fact]
    public async Task AQueryGoesToTheRunsGateway()
    {
        var query = new QueryCommand<Dictionary<string, object?>>();
        _gateway.Setup(gateway => gateway.Execute<int>(query, Orders, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Succeeded(3));
        _gateway.Setup(gateway => gateway.Execute<int>(query, OrdersTable, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Succeeded(4));

        (await Given().Execute<int>(query, Orders, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBe(3);
        (await Given().Execute<int>(query, OrdersTable, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBe(4);
    }

    private static void Refused(Result result, string target)
    {
        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("it would write to " + target);
    }

    private static void Refused<T>(Result<T> result, string target)
    {
        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("it would write to " + target);
    }

    private IDataGateway Given() =>
        new DataTestRunContext(
            _gateway.Object, Mock.Of<IDataSetConfigurationProvider>(), Mock.Of<IConnectionConfigurationProvider>(), TimeProvider.System).Gateway;
}
