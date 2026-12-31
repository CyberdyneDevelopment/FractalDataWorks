using System;
using System.Linq;
using System.Text.Json;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The request parts the data set kind scenarios send. An update restates a field and a source whole, so a value the update route would not keep
/// when left out is stated every time.
/// </summary>
internal static class DataSetKindBodies
{
    internal const string OrdersField = "OrderKey";
    internal const string CustomersField = "CustomerKey";
    internal const string OrdersSource = "Orders";

    // A page of a data set is read in the order of its key fields and a data set that declares none is refused (DataSetKeyOrder): the order is
    // never taken from the source container's key. OrderKey identifies a row of the data set, so it is its key; CustomerKey is not.
    internal static object OrdersFieldBody() => Field(OrdersField, isKey: true);

    internal static object OrdersKeyBody() => new { keyName = OrdersField, keyType = "Surrogate" };

    internal static object CustomersFieldBody() => Field(CustomersField, isKey: false);

    private static object Field(string name, bool isKey) => new { name, dataType = "Int32", isNullable = false, isFilterable = true, isKey };

    internal static object Orders() => Source(
        OrdersSource, ScenarioHost.Required(ScenarioHost.DataStoreVariable), ScenarioHost.Required(ScenarioHost.PathVariable), "KindOrders", 1, OrdersField);

    internal static object Customers(string field) => Source(
        "Customers", ScenarioHost.Required(ScenarioHost.DataStoreVariable), ScenarioHost.Required(ScenarioHost.PathVariable), "KindCustomers", 2, field);

    internal static object Closed(int priority) => Source(
        "Closed", ScenarioHost.Required(ScenarioHost.DataStoreVariable), ScenarioHost.Required(ScenarioHost.PathVariable), "KindClosed", priority, OrdersField);

    internal static object Regions(string dataStoreName) => Source(
        "Regions", dataStoreName, ScenarioHost.Required(ScenarioHost.PathVariable), "KindRegions", 2, OrdersField);

    /// <summary>
    /// The second data store: a record of its own over the connection of the scenario data store, with that store's path and the regions
    /// container, whose table the data fixture creates in the path's schema. It needs no secret of its own.
    /// </summary>
    /// <param name="name">The new store's name.</param>
    /// <param name="first">The scenario data store as the host answers it.</param>
    internal static object RegionsStore(string name, JsonElement first)
    {
        var pathName = ScenarioHost.Required(ScenarioHost.PathVariable);
        var path = first.GetProperty("paths").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), pathName, StringComparison.OrdinalIgnoreCase));
        var connectionName = first.TryGetProperty("connectionName", out var connection) ? connection.GetString() : null;
        if (string.IsNullOrWhiteSpace(connectionName))
            throw new InvalidOperationException(
                "The scenario data store's answer gives no connection name. It is given only to a person who may read connections (connections:read).");

        var regions = new
        {
            id = Guid.NewGuid(),
            name = "KindRegions",
            containerType = "Table",
            fields = new[] { new { name = "Id", dataType = "int", frameworkDataType = "Int32", isNullable = false, ordinal = 1 } },
            keys = new[] { new { id = Guid.NewGuid(), name = "PK_Scenario_KindRegions", typeId = "Surrogate", keyFields = new[] { new { fieldName = "Id", ordinal = 0 } } } },
        };

        return new
        {
            name,
            connectionName,
            storeType = first.GetProperty("storeType").GetString(),
            isActive = true,
            paths = new[] { new { name = pathName, physicalPath = path.GetProperty("pathValue").GetString(), containers = new[] { regions } } },
        };
    }

    // Every container of the fixture has the one column Id; a source maps its field to it.
    private static object Source(string sourceName, string dataStoreName, string pathValue, string containerName, int priority, params string[] fields) => new
    {
        sourceName,
        dataStoreName,
        pathValue,
        containerName,
        sourceKind = "DataStore",
        priority,
        supportsPredicatePushdown = true,
        fieldMappings = fields.Select((field, ordinal) => new { dataSetFieldName = field, sourceFieldName = "Id", ordinal }).ToArray(),
    };
}
