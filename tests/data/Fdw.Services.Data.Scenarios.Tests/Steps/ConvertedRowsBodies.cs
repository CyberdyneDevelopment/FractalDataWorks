using System;
using System.Linq;
using System.Text.Json;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The request parts and the expected rows of the converted data set scenarios (FDW-8516). The tables are the fixture's KindConvLeft and KindConvRight
/// (`Fixture/setup-convert-data.sql`): the columns Id, K1, K2 and LV on the left, Id, K1, K2 and RV on the right.
/// </summary>
internal static class ConvertedRowsBodies
{
    internal const string Left = "KindConvLeft";
    internal const string Right = "KindConvRight";

    // The five rows of the left table, as a data set that renames its columns to LId, LK1, LK2 and LV answers them (row 4's K2 is null).
    internal static readonly string[] LeftRows =
    [
        """{"LId":1,"LK1":1,"LK2":"a","LV":"L1a"}""",
        """{"LId":2,"LK1":1,"LK2":"b","LV":"L1b"}""",
        """{"LId":3,"LK1":2,"LK2":"a","LV":"L2a"}""",
        """{"LId":4,"LK1":3,"LK2":null,"LV":"L3n"}""",
        """{"LId":5,"LK1":4,"LK2":"d","LV":"L4d"}""",
    ];

    // The two rows a join on K1 and K2 gives: the left rows 1 and 5 with the right rows 1 and 4.
    internal static readonly string[] JoinedRows =
    [
        """{"LId":1,"LK1":1,"LK2":"a","LV":"L1a","RId":1,"RK1":1,"RK2":"a","RV":"R1a"}""",
        """{"LId":5,"LK1":4,"LK2":"d","LV":"L4d","RId":4,"RK1":4,"RK2":"d","RV":"R4d"}""",
    ];

    // The rows of the hand-made graph: the fields LId (fed by Id) and LV.
    internal static readonly string[] HandMadeRows =
    [
        """{"LId":1,"LV":"L1a"}""",
        """{"LId":2,"LV":"L1b"}""",
        """{"LId":3,"LV":"L2a"}""",
        """{"LId":4,"LV":"L3n"}""",
        """{"LId":5,"LV":"L4d"}""",
    ];

    // The ten rows a union of the two tables gives (FDW-8882): the left rows, then the right rows, each under the field names Id, K1, K2 and V.
    internal static readonly string[] UnionedRows =
    [
        """{"Id":1,"K1":1,"K2":"a","V":"L1a"}""",
        """{"Id":2,"K1":1,"K2":"b","V":"L1b"}""",
        """{"Id":3,"K1":2,"K2":"a","V":"L2a"}""",
        """{"Id":4,"K1":3,"K2":null,"V":"L3n"}""",
        """{"Id":5,"K1":4,"K2":"d","V":"L4d"}""",
        """{"Id":1,"K1":1,"K2":"a","V":"R1a"}""",
        """{"Id":2,"K1":1,"K2":"c","V":"R1c"}""",
        """{"Id":3,"K1":2,"K2":"b","V":"R2b"}""",
        """{"Id":4,"K1":4,"K2":"d","V":"R4d"}""",
        """{"Id":5,"K1":5,"K2":null,"V":"R5n"}""",
    ];

    /// <summary>A row as a canonical line: its members by name, in order, with the values as JSON.</summary>
    internal static string Canonical(JsonElement row) =>
        "{" + string.Join(",", row.EnumerateObject().OrderBy(member => member.Name, StringComparer.Ordinal).Select(member => $"\"{member.Name}\":{member.Value.GetRawText()}")) + "}";

    internal static string Canonical(string rowJson)
    {
        using var row = JsonDocument.Parse(rowJson);
        return Canonical(row.RootElement);
    }

    // The stored filters of the FDW-8657 scenario: a text not-equal on a column that holds a null, and a number not-equal.
    internal static object[] NotANorFour() =>
    [
        new { fieldName = "LK2", @operator = "NotEqual", value = "a", dataType = "String" },
        new { fieldName = "LK1", @operator = "NotEqual", value = "4", dataType = "Int32" },
    ];

    internal static object IdField(string name) => new { name, dataType = "Int32", isNullable = false, isFilterable = true, isKey = true };

    internal static object IntField(string name) => new { name, dataType = "Int32", isNullable = true, isFilterable = true, isKey = false };

    internal static object TextField(string name) => new { name, dataType = "String", isNullable = true, isFilterable = true, isKey = false };

    // The keys of a body's fields: one for each field marked as key.
    internal static object[] Keys(object[] fields) =>
        [.. fields.Select(field => JsonSerializer.SerializeToElement(field))
            .Where(field => field.GetProperty("isKey").GetBoolean())
            .Select(field => (object)new { keyName = field.GetProperty("name").GetString(), keyType = "Surrogate" })];

    internal static object[] LeftFields() => [IdField("LId"), IntField("LK1"), TextField("LK2"), TextField("LV")];

    internal static object[] RightFields() => [IntField("RId"), IntField("RK1"), TextField("RK2"), TextField("RV")];

    internal static object LeftSource() => Source("Left", ScenarioHost.Required(ScenarioHost.DataStoreVariable), Left, 1, ("LId", "Id"), ("LK1", "K1"), ("LK2", "K2"), ("LV", "LV"));

    internal static object RightSource(string dataStoreName) =>
        Source("Right", dataStoreName, Right, 2, ("RId", "Id"), ("RK1", "K1"), ("RK2", "K2"), ("RV", "RV"));

    // Both sides map the one field K1, as a join on same-named keys does.
    internal static object[] SharedFields() => [IdField("Id"), IntField("K1"), TextField("LV"), TextField("RV")];

    internal static object SharedLeft() => Source("Left", ScenarioHost.Required(ScenarioHost.DataStoreVariable), Left, 1, ("Id", "Id"), ("K1", "K1"), ("LV", "LV"));

    internal static object SharedRight(string dataStoreName) => Source("Right", dataStoreName, Right, 2, ("K1", "K1"), ("RV", "RV"));

    // The fields of a union of the two tables: both sides map their columns to these names.
    internal static object[] UnionFields() => [IdField("Id"), IntField("K1"), TextField("K2"), TextField("V")];

    internal static object UnionLeft() => Source("Left", ScenarioHost.Required(ScenarioHost.DataStoreVariable), Left, 1, ("Id", "Id"), ("K1", "K1"), ("K2", "K2"), ("V", "LV"));

    internal static object UnionRight(string dataStoreName) => Source("Right", dataStoreName, Right, 2, ("Id", "Id"), ("K1", "K1"), ("K2", "K2"), ("V", "RV"));

    internal static object[] Joins(string type, params (string Left, string Right)[] pairs) =>
        [new { leftSource = "Left", rightSource = "Right", joinType = type, columns = pairs.Select(pair => new { leftField = pair.Left, rightField = pair.Right }).ToArray() }];

    private static object Source(string sourceName, string dataStoreName, string container, int priority, params (string Field, string Column)[] mappings) => new
    {
        sourceName,
        dataStoreName,
        pathValue = ScenarioHost.Required(ScenarioHost.PathVariable),
        containerName = container,
        sourceKind = "DataStore",
        priority,
        supportsPredicatePushdown = true,
        fieldMappings = mappings.Select((mapping, ordinal) => new { dataSetFieldName = mapping.Field, sourceFieldName = mapping.Column, ordinal }).ToArray(),
    };

    /// <summary>The second data store: a record of its own over the connection of the scenario data store, with that store's path and the right table's container.</summary>
    internal static object RightStore(string name, JsonElement first)
    {
        var pathName = ScenarioHost.Required(ScenarioHost.PathVariable);
        var path = first.GetProperty("paths").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), pathName, StringComparison.OrdinalIgnoreCase));
        var connectionName = first.TryGetProperty("connectionName", out var connection) ? connection.GetString() : null;
        if (string.IsNullOrWhiteSpace(connectionName))
            throw new InvalidOperationException(
                "The scenario data store's answer gives no connection name. It is given only to a person who may read connections (connections:read).");

        var right = new
        {
            id = Guid.NewGuid(),
            name = Right,
            containerType = "Table",
            fields = new object[]
            {
                new { name = "Id", dataType = "int", frameworkDataType = "Int32", isNullable = false, ordinal = 1 },
                new { name = "K1", dataType = "int", frameworkDataType = "Int32", isNullable = true, ordinal = 2 },
                new { name = "K2", dataType = "varchar", frameworkDataType = "String", isNullable = true, ordinal = 3 },
                new { name = "RV", dataType = "varchar", frameworkDataType = "String", isNullable = true, ordinal = 4 },
            },
            keys = new[] { new { id = Guid.NewGuid(), name = "PK_Scenario_" + Right, typeId = "Surrogate", keyFields = new[] { new { fieldName = "Id", ordinal = 0 } } } },
        };

        return new
        {
            name,
            connectionName,
            storeType = first.GetProperty("storeType").GetString(),
            isActive = true,
            paths = new[] { new { name = pathName, physicalPath = path.GetProperty("pathValue").GetString(), containers = new[] { right } } },
        };
    }

    /// <summary>A Graph data set made by hand: one ContainerSource over the left table, and the fields out LId (fed by the output field Id) and LV.</summary>
    internal static object HandMadeGraph(string name) => new
    {
        name,
        version = "1.0",
        fieldsOut = new[]
        {
            new { name = "LId", dataType = "Int32", isNullable = false, isFilterable = true, isKey = true, ordinal = 0, fedByComponent = "left", fedByField = "Id" },
            new { name = "LV", dataType = "String", isNullable = true, isFilterable = true, isKey = false, ordinal = 1, fedByComponent = "left", fedByField = "LV" },
        },
        fieldsOutComponent = "left",
        fieldsOutOutput = "output",
        components = new[]
        {
            new
            {
                name = "left",
                kind = "ContainerSource",
                settings = new { dataStore = ScenarioHost.Required(ScenarioHost.DataStoreVariable), path = ScenarioHost.Required(ScenarioHost.PathVariable), container = Left, batchSize = 10 },
            },
        },
        links = Array.Empty<object>(),
    };
}
