using System.Linq;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The request body of FDW-8247's host proof: a Simple data set over the file join fixture's JoinOrders, whose one source states its data store,
/// path and container and no connection name. The read takes the connection from the data store, and so does the start of a run.
/// </summary>
internal static class StoreOnlySourceBodies
{
    // One source, so the data set is Simple: no source combination and no join (DataSetQueryHelper.ValidateKindParts refuses either on a Simple one).
    internal static object DataSet(string name, string store)
    {
        var path = ScenarioHost.Required(ScenarioHost.FilePathVariable);
        return new
        {
            name,
            version = "1.0",
            fields = new[] { Field("Id", true), Field("Region", false) },
            sources = new[]
            {
                new
                {
                    sourceName = "Orders",
                    dataStoreName = store,
                    pathValue = path,
                    containerName = FileJoinBodies.Orders,
                    sourceKind = "DataStore",
                    priority = 1,
                    supportsPredicatePushdown = true,
                    fieldMappings = new[] { "Id", "Region" }.Select((field, ordinal) => new { dataSetFieldName = field, sourceFieldName = field, ordinal }).ToArray(),
                },
            },
        };
    }

    private static object Field(string name, bool isKey) => new { name, dataType = "String", isNullable = false, isKey, isFilterable = true };
}
