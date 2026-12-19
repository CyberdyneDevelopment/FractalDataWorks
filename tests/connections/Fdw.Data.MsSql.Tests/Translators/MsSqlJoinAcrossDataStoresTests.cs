using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql;
using Fdw.Results;
using Fdw.Schema;
using Fdw.Services.Connections;
using Fdw.Services.Data.Builders;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>
/// FDW-9967: what a query can join or stack is bounded by its connection and not by its data store. The containers are built by the real
/// <see cref="DataStoreBuilderBase"/>, with the other data stores of the connection declared to it, and translated by the real translator.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlJoinAcrossDataStoresTests
{
    private static readonly Guid Connection = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid OtherConnection = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    private sealed class TableStoreBuilder : DataStoreBuilderBase
    {
        protected override IDataField BuildField(DataContainerFieldConfiguration fieldCfg)
            => new MsSqlDataField(
                fieldCfg.Name, fieldCfg.Description, fieldCfg.Ordinal, fieldCfg.IsNullable,
                (DataTypeOptionBase)MsSqlNativeTypeResolver.Resolve(fieldCfg.DataType),
                precision: null, scale: null, maxLength: null, collation: null, DatumTypes.ById(fieldCfg.DatumTypeId));

        protected override IDataContainer BuildContainer(
            DataContainerConfiguration containerCfg,
            IDataNodePath parent,
            IReadOnlyList<IDataField> fields,
            IReadOnlyList<IContainerKey> keys,
            IGenericResult<IReadOnlyList<ReferencingKeyBinding>> referencingKeys)
            => new MsSqlTableContainer(
                containerCfg.Name, containerCfg.Description, parent, fields.OfType<IMsSqlDataField>().ToList(), keys, referencingKeys,
                new DatabasePath(null, parent.Name, containerCfg.Name), FormatTypes.Tabular, new Dictionary<string, object>(StringComparer.Ordinal));
    }

    private static DataStoreImplementationConfiguration Store(string name, Guid connection, params (string Schema, string Table)[] tables) => new()
    {
        ConnectionId = connection,
        Id = Guid.NewGuid(),
        Name = name,
        Paths = [.. tables.GroupBy(table => table.Schema, StringComparer.Ordinal).Select(schema => new DataPathConfiguration
        {
            Id = Guid.NewGuid(),
            Name = schema.Key,
            Containers = [.. schema.Select(table => new DataContainerConfiguration
            {
                Id = Guid.NewGuid(),
                Name = table.Table,
                TypeId = "Table",
                Fields =
                [
                    new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", DataType = "nvarchar", Ordinal = 0, DatumTypeId = DatumTypes.ByName("Attribute").Id },
                    new DataContainerFieldConfiguration { Id = Guid.NewGuid(), Name = "RegionId", DataType = "nvarchar", Ordinal = 1, DatumTypeId = DatumTypes.ByName("Attribute").Id },
                ],
            })],
        })],
    };

    // The queried table, sales.Orders of the data store "Sales", built with the other data stores given as those of its connection.
    private static async Task<IDataContainer> Orders(DataStoreImplementationConfiguration own, params DataStoreImplementationConfiguration[] others)
    {
        var builder = new TableStoreBuilder();
        builder.Configure(own).IsSuccess.ShouldBeTrue();
        builder.DeclareSiblings([.. others]);
        var built = await builder.Build(TestContext.Current.CancellationToken);
        built.IsSuccess.ShouldBeTrue(built.CurrentMessage);
        return built.Value!.Path("sales").Value!.Container("Orders").Value!;
    }

    private static Task<IGenericResult<Microsoft.Data.SqlClient.SqlCommand>> JoinRegion(IDataContainer orders, string? pathName = null)
        => new MsSqlQueryTranslator().Translate(
            new QueryCommand<Dictionary<string, object?>>
            {
                Joins = [new JoinExpression { TargetContainerName = "Region", TargetPathName = pathName, JoinType = "Inner", JoinConditions = [("RegionId", "Id")] }],
            },
            orders, NullLogger.Instance, TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AJoinToATableOfAnotherDataStoreOnTheConnectionIsOneStatement()
    {
        var orders = await Orders(Store("Sales", Connection, ("sales", "Orders")), Store("Reference", Connection, ("ref", "Region")));

        var result = await JoinRegion(orders);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.Value!.CommandText.ShouldContain("FROM [sales].[Orders]");
        result.Value.CommandText.ShouldContain("JOIN [ref].[Region]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheSameJoinToATableOnAnotherConnectionIsRefused()
    {
        var orders = await Orders(Store("Sales", Connection, ("sales", "Orders")), Store("Reference", OtherConnection, ("ref", "Region")));

        var result = await JoinRegion(orders);

        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldEndWith("-21030");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task OneTableHeldByTwoOtherDataStoresIsNotAmbiguous()
    {
        var orders = await Orders(
            Store("Sales", Connection, ("sales", "Orders")),
            Store("Geography", Connection, ("ref", "Region")),
            Store("Reference", Connection, ("ref", "Region")));

        var result = await JoinRegion(orders);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.Value!.CommandText.ShouldContain("JOIN [ref].[Region]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATableTheQueriedDataStoreAndAnotherBothHoldIsNotAmbiguous()
    {
        var orders = await Orders(
            Store("Sales", Connection, ("sales", "Orders"), ("ref", "Region")),
            Store("Reference", Connection, ("ref", "Region")));

        var result = await JoinRegion(orders);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.Value!.CommandText.ShouldContain("JOIN [ref].[Region]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TwoDifferentTablesOfOneNameOnTheConnectionAreRefusedWithTheirDataStores()
    {
        var orders = await Orders(
            Store("Sales", Connection, ("sales", "Orders")),
            Store("Geography", Connection, ("geo", "Region")),
            Store("Reference", Connection, ("ref", "Region")));

        var result = await JoinRegion(orders);

        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldEndWith("-21030");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("geo (data store Geography), ref (data store Reference)");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStatedPathOfAnotherDataStoreSaysWhichTableIsJoined()
    {
        var orders = await Orders(
            Store("Sales", Connection, ("sales", "Orders")),
            Store("Geography", Connection, ("geo", "Region")),
            Store("Reference", Connection, ("ref", "Region")));

        var result = await JoinRegion(orders, "geo");

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.Value!.CommandText.ShouldContain("JOIN [geo].[Region]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AUnionStacksATableOfAnotherDataStoreOnTheConnection()
    {
        var orders = await Orders(Store("Sales", Connection, ("sales", "Orders")), Store("History", Connection, ("hist", "OldOrders")));

        var result = await new MsSqlQueryTranslator().Translate(
            new QueryCommand<Dictionary<string, object?>>
            {
                Projection = new ProjectionExpression { Fields = [new ProjectionField { PropertyName = "Id", Alias = "Id" }] },
                Unions = [new UnionBranch { ContainerName = "OldOrders", Fields = [new ProjectionField { PropertyName = "Id", Alias = "Id" }] }],
            },
            orders, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.Value!.CommandText.ShouldContain("UNION ALL");
        result.Value.CommandText.ShouldContain("[hist].[OldOrders]");
    }
}
