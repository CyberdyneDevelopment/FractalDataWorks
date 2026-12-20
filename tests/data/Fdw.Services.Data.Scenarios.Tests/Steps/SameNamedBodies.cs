using System;
using System.Linq;
using System.Text.Json;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The request parts and the expected rows of the same-named container scenarios (FDW-8945). The tables are the fixture's (`Fixture/setup-same-name-data.sql`): in the
/// scenario data store's own path KindSameRef (Id, Symbol: ONE, TWO) and KindSamePrice (Id, RefId, Price); in a second path a KindSameRef of its own (UNO, DOS, TRES).
/// </summary>
internal static class SameNamedBodies
{
    internal const string SecondSchemaVariable = "FDW_SCENARIO_SAME_NAME_SCHEMA";
    internal const string SecondPath = "SameNameTwo";
    internal const string Ref = "KindSameRef";
    internal const string Price = "KindSamePrice";

    // The two prices joined to the references of the first path, and of the second.
    internal static readonly string[] PricesWithFirstSymbols =
    [
        """{"PriceId":1,"RefId":1,"Price":100,"RId":1,"Symbol":"ONE"}""",
        """{"PriceId":2,"RefId":2,"Price":200,"RId":2,"Symbol":"TWO"}""",
    ];

    internal static readonly string[] PricesWithSecondSymbols =
    [
        """{"PriceId":1,"RefId":1,"Price":100,"RId":1,"Symbol":"UNO"}""",
        """{"PriceId":2,"RefId":2,"Price":200,"RId":2,"Symbol":"DOS"}""",
    ];

    // The references of both paths stacked.
    internal static readonly string[] BothPathsReferences =
    [
        """{"Id":1,"Symbol":"ONE"}""",
        """{"Id":2,"Symbol":"TWO"}""",
        """{"Id":1,"Symbol":"UNO"}""",
        """{"Id":2,"Symbol":"DOS"}""",
        """{"Id":3,"Symbol":"TRES"}""",
    ];

    internal static object[] JoinFields() =>
    [
        ConvertedRowsBodies.IdField("PriceId"), ConvertedRowsBodies.IntField("RefId"), ConvertedRowsBodies.IntField("Price"),
        ConvertedRowsBodies.IntField("RId"), ConvertedRowsBodies.TextField("Symbol"),
    ];

    internal static object[] UnionFields() => [ConvertedRowsBodies.IdField("Id"), ConvertedRowsBodies.TextField("Symbol")];

    internal static object PriceSource(string dataStoreName) =>
        Source("Prices", dataStoreName, ScenarioHost.Required(ScenarioHost.PathVariable), Price, 1, ("PriceId", "Id"), ("RefId", "RefId"), ("Price", "Price"));

    internal static object RefSource(string sourceName, string dataStoreName, string pathName, int priority) =>
        Source(sourceName, dataStoreName, pathName, Ref, priority, ("RId", "Id"), ("Symbol", "Symbol"));

    internal static object UnionSource(string sourceName, string dataStoreName, string pathName, int priority) =>
        Source(sourceName, dataStoreName, pathName, Ref, priority, ("Id", "Id"), ("Symbol", "Symbol"));

    // The references of the first path joined to the references of the second: two containers of one name in one statement.
    internal static object[] SelfJoinFields() =>
        [ConvertedRowsBodies.IdField("Id"), ConvertedRowsBodies.TextField("Symbol"), ConvertedRowsBodies.IntField("OtherId"), ConvertedRowsBodies.TextField("OtherSymbol")];

    internal static object SecondRefSource(string sourceName, string dataStoreName, string pathName, int priority) =>
        Source(sourceName, dataStoreName, pathName, Ref, priority, ("OtherId", "Id"), ("OtherSymbol", "Symbol"));

    internal static object[] RefToRef() =>
        [new { leftSource = "First", rightSource = "Second", joinType = "Inner", columns = new[] { new { leftField = "Id", rightField = "OtherId" } } }];

    internal static object[] PriceToRef() =>
        [new { leftSource = "Prices", rightSource = "References", joinType = "Inner", columns = new[] { new { leftField = "RefId", rightField = "RId" } } }];

    private static object Source(string sourceName, string dataStoreName, string pathName, string container, int priority, params (string Field, string Column)[] mappings) => new
    {
        sourceName,
        dataStoreName,
        pathValue = pathName,
        containerName = container,
        sourceKind = "DataStore",
        priority,
        supportsPredicatePushdown = true,
        fieldMappings = mappings.Select((mapping, ordinal) => new { dataSetFieldName = mapping.Field, sourceFieldName = mapping.Column, ordinal }).ToArray(),
    };

    private static object Field(string name, string type, string framework, bool nullable, int ordinal) =>
        new { name, dataType = type, frameworkDataType = framework, isNullable = nullable, ordinal };

    private static object Container(string name, params object[] fields) => new
    {
        id = Guid.NewGuid(),
        name,
        containerType = "Table",
        fields,
        keys = new[] { new { id = Guid.NewGuid(), name = "PK_Scenario_" + name, typeId = "Surrogate", keyFields = new[] { new { fieldName = "Id", ordinal = 0 } } } },
    };

    /// <summary>
    /// A data store of its own over the connection of the scenario data store, with two paths: the scenario path (KindSameRef and KindSamePrice) and a second one, over
    /// the second schema, that holds a KindSameRef of its own.
    /// </summary>
    internal static object Store(string name, JsonElement first)
    {
        var pathName = ScenarioHost.Required(ScenarioHost.PathVariable);
        var path = first.GetProperty("paths").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), pathName, StringComparison.OrdinalIgnoreCase));
        var connectionName = first.TryGetProperty("connectionName", out var connection) ? connection.GetString() : null;
        if (string.IsNullOrWhiteSpace(connectionName))
            throw new InvalidOperationException(
                "The scenario data store's answer gives no connection name. It is given only to a person who may read connections (connections:read).");

        // Each path holds a container of its own, so each is written with an id of its own.
        var reference = Container(
            Ref, Field("Id", "int", "Int32", false, 1), Field("Symbol", "varchar", "String", false, 2));
        var secondReference = Container(
            Ref, Field("Id", "int", "Int32", false, 1), Field("Symbol", "varchar", "String", false, 2));
        var price = Container(
            Price, Field("Id", "int", "Int32", false, 1), Field("RefId", "int", "Int32", false, 2), Field("Price", "int", "Int32", false, 3));

        return new
        {
            name,
            connectionName,
            storeType = first.GetProperty("storeType").GetString(),
            isActive = true,
            paths = new object[]
            {
                new { name = pathName, physicalPath = path.GetProperty("pathValue").GetString(), containers = new[] { reference, price } },
                new { name = SecondPath, physicalPath = ScenarioHost.Required(SecondSchemaVariable), containers = new[] { secondReference } },
            },
        };
    }
}
