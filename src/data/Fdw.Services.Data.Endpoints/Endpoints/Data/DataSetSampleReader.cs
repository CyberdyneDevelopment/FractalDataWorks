using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Reads a data set's samples, and the distinct values already loaded for one field.</summary>
internal static class DataSetSampleReader
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<List<DataSetSampleResponse>>> ListForDataSet(
        IDataGateway gateway, string dataStoreName, string pathName,
        Guid dataSetImplementationId, IReadOnlyDictionary<Guid, string> fieldNamesById, IReadOnlyDictionary<Guid, string> descriptionsById, CancellationToken ct)
    {
        var sampleTarget = new DataStoreTarget(dataStoreName, pathName, "DataSetSample");
        var samplesCommand = new QueryCommand<DataSetSampleConfiguration>
        {
            Filter = CurrentFilter("DataSetId", dataSetImplementationId)
        };
        var samples = await gateway.Execute<IEnumerable<DataSetSampleConfiguration>>(samplesCommand, sampleTarget, ct).ConfigureAwait(false);
        if (!samples.HasSucceeded(out var samplesValue) || samplesValue is null) return samples.PassUp<List<DataSetSampleResponse>>();

        var responses = new List<DataSetSampleResponse>();
        foreach (var sample in samplesValue)
        {
            var rows = await LoadRows(gateway, dataStoreName, pathName, sample.Id, fieldNamesById, ct).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var rowsValue)) return rows.PassUp<List<DataSetSampleResponse>>();

            responses.Add(new DataSetSampleResponse
            {
                Name = sample.Name,
                Description = descriptionsById.TryGetValue(sample.Id, out var text) ? text : null,
                IsDefault = sample.IsDefault,
                Rows = rowsValue!,
            });
        }

        return Result<List<DataSetSampleResponse>>.Succeeded(responses);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<string>>> DistinctValuesForField(
        IDataGateway gateway, string dataStoreName, string pathName, Guid dataSetFieldId, CancellationToken ct)
    {
        var valueTarget = new DataStoreTarget(dataStoreName, pathName, "DataSetSampleValue");
        var valuesCommand = new QueryCommand<DataSetSampleValueConfiguration>
        {
            Filter = CurrentFilter("DataSetFieldId", dataSetFieldId)
        };
        var values = await gateway.Execute<IEnumerable<DataSetSampleValueConfiguration>>(valuesCommand, valueTarget, ct).ConfigureAwait(false);
        if (!values.HasSucceeded(out var valuesValue) || valuesValue is null) return values.PassUp<IReadOnlyList<string>>();

        var distinct = valuesValue
            .Select(v => v.Value)
            .Where(v => v is not null)
            .Select(v => v!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return Result<IReadOnlyList<string>>.Succeeded(distinct);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<List<Dictionary<string, string?>>>> LoadRows(
        IDataGateway gateway, string dataStoreName, string pathName,
        Guid dataSetSampleId, IReadOnlyDictionary<Guid, string> fieldNamesById, CancellationToken ct)
    {
        var rowTarget = new DataStoreTarget(dataStoreName, pathName, "DataSetSampleRow");
        var rowsCommand = new QueryCommand<DataSetSampleRowConfiguration>
        {
            Filter = CurrentFilter("DataSetSampleId", dataSetSampleId)
        };
        var rows = await gateway.Execute<IEnumerable<DataSetSampleRowConfiguration>>(rowsCommand, rowTarget, ct).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null) return rows.PassUp<List<Dictionary<string, string?>>>();

        var result = new List<Dictionary<string, string?>>();
        foreach (var row in rowsValue.OrderBy(r => r.Ordinal))
        {
            var valueTarget = new DataStoreTarget(dataStoreName, pathName, "DataSetSampleValue");
            var valuesCommand = new QueryCommand<DataSetSampleValueConfiguration>
            {
                Filter = CurrentFilter("DataSetSampleRowId", row.Id)
            };
            var values = await gateway.Execute<IEnumerable<DataSetSampleValueConfiguration>>(valuesCommand, valueTarget, ct).ConfigureAwait(false);
            if (!values.HasSucceeded(out var valuesValue) || valuesValue is null) return values.PassUp<List<Dictionary<string, string?>>>();

            var cells = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var value in valuesValue)
            {
                if (fieldNamesById.TryGetValue(value.DataSetFieldId, out var fieldName))
                    cells[fieldName] = value.Value;
            }

            result.Add(cells);
        }

        return Result<List<Dictionary<string, string?>>>.Succeeded(result);
    }

    private static FilterExpression CurrentFilter(string propertyName, Guid value) => new()
    {
        Root = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = propertyName, Operator = FilterOperators.ByName("Equal"), Value = value },
                new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
            ]
        }
    };
}
