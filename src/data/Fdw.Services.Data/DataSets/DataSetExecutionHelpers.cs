using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Data.Transformations;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Fdw.Services.Data.Transformations;
using Fdw.Configuration;
using Fdw.Data.DataSets;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Shared row-level execution helpers for dataset type strategies (Simple, Compound, Federated).
/// Centralizes physical→logical field rename, calculated field application, and dictionary-to-type
/// conversion so no strategy duplicates them.
/// </summary>
internal static class DataSetExecutionHelpers
{
    /// <summary>What a run reaches through the sources of a data set of a kind that reads and writes its sources (FDW-8269).</summary>
    /// <param name="dataSet">The data set, as the data set provider reads it.</param>
    /// <param name="kind">The kind asked, for the refusal of a record that is not a data set.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Each source's data store and the sources that state none; or <c>DataSetKindMismatch</c>.</returns>
    [ReturnsResultCodes(60003)]
    internal static Result<DataSetReach> SourceReach(IGenericConfiguration dataSet, string kind, ILogger logger)
        => dataSet is IDataSetImplementationConfiguration config
            ? Result<DataSetReach>.Succeeded(DataSetSourceReach.Of(config))
            : ReachKindMismatch(dataSet, kind, logger);

    /// <summary>The refusal of a kind asked what a run reaches through a record that is not one of its own (FDW-8269).</summary>
    /// <param name="dataSet">The record asked about.</param>
    /// <param name="kind">The kind asked.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns><c>DataSetKindMismatch</c>, stating the record's id and the kind.</returns>
    [ReturnsResultCodes(60003)]
    internal static Result<DataSetReach> ReachKindMismatch(IGenericConfiguration dataSet, string kind, ILogger logger)
        => Failure.From(DataServiceResultCodes.ByName("DataSetKindMismatch"), logger, ResultDetails.Create("dataSet", dataSet.Id.ToString("D"), "kind", kind));

    /// <summary>Refuses a run whose configuration is not of the kind that runs it.</summary>
    /// <param name="ctx">The execution context.</param>
    /// <param name="kind">The kind that was asked to run the data set.</param>
    /// <typeparam name="T">The result type the failure is returned as.</typeparam>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(60003)]
    internal static Result<T> KindMismatch<T>(DataSetExecutionContext ctx, string kind)
        => Failure.From(DataServiceResultCodes.ByName("DataSetKindMismatch"), ctx.Logger, ResultDetails.Create("dataSet", ctx.Config.Name, "kind", kind));

    /// <summary>
    /// Returns the name of the path a source's container is in, as a join or a union states it (FDW-8945): the source's stored path, or null when it states none, which a
    /// join or union reads as the container's name only.
    /// </summary>
    internal static string? GetPathName(DataSetSourceConfiguration source) =>
        string.IsNullOrEmpty(source.PathValue) ? null : source.PathValue;

    /// <summary>
    /// Returns the container name for a source: ContainerName → HttpEndpoint → FilePath → null.
    /// Null means no container is configured; the caller must fail loud.
    /// </summary>
    internal static string? GetContainerName(DataSetSourceConfiguration source)
    {
        if (!string.IsNullOrEmpty(source.ContainerName))
            return source.ContainerName;
        if (!string.IsNullOrEmpty(source.HttpEndpoint))
            return source.HttpEndpoint;
        if (!string.IsNullOrEmpty(source.FilePath))
            return source.FilePath;
        return null;
    }

    /// <summary>
    /// Applies physical→logical field renames using the supplied mapping (key=logical, value=physical)
    /// inverted at call time. Returns a new result with renamed rows; unmapped physical keys pass
    /// through unchanged. Only operates on row-enumerable T values.
    /// </summary>
    [ReturnsResultCodes(31008)]
    [ReturnsCodesOfArgument(nameof(sourceResult))]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsResultCodeRange(60000, 69999)]
    internal static Result<T> ApplyFieldRename<T>(
        DataSetExecutionContext ctx,
        Result<T> sourceResult,
        IReadOnlyDictionary<string, string> fieldMappings,
        string sourceName)
    {
        if (!sourceResult.HasSucceeded(out var source) || source == null)
            return sourceResult;

        if (source is string)
            return sourceResult;
        if (source is not System.Collections.IEnumerable enumerable)
            return sourceResult;

        var physicalToLogical = PhysicalToLogical(fieldMappings);

        DataGatewayLogger<DataSetExecutionContext>.ApplyingFieldRename(ctx.Logger.ForOwner<DataSetExecutionContext>(), physicalToLogical.Count, sourceName);

        var renamedRows = new List<Dictionary<string, object?>>();
        foreach (var item in enumerable)
        {
            if (item == null) continue;
            var dictResult = ObjectToDictionary(item, ctx.Logger);
            if (!dictResult.HasSucceeded(out var dict))
                return dictResult.PassUp<T>();

            var original = dict!;
            var renamed = new Dictionary<string, object?>(original.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in original)
            {
                var logicalKey = physicalToLogical.TryGetValue(kvp.Key, out var lk) ? lk : kvp.Key;
                renamed[logicalKey] = kvp.Value;
            }
            renamedRows.Add(renamed);
        }

        return ConvertDictionariesToType<T>(ctx, renamedRows);
    }

    /// <summary>
    /// A source's field mappings turned round: physical name to logical name (FDW-3629). The one place both renames read them, the row
    /// rename (<see cref="ApplyFieldRename{T}"/>) and the record rename (<see cref="RenameToLogical"/>), so they cannot drift apart.
    /// </summary>
    /// <param name="fieldMappings">The source's mappings, logical name to physical name.</param>
    /// <returns>The mappings keyed by physical name, compared without regard to case.</returns>
    internal static Dictionary<string, string> PhysicalToLogical(IReadOnlyDictionary<string, string> fieldMappings)
    {
        var physicalToLogical = new Dictionary<string, string>(fieldMappings.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in fieldMappings)
            physicalToLogical[kvp.Value] = kvp.Key;
        return physicalToLogical;
    }

    /// <summary>
    /// Gives records read from a source the data set's logical names (FDW-3629): the schema is rebuilt once with each mapped field under its
    /// logical name, and the records are pointed at it. Unmapped fields keep their names, as <see cref="ApplyFieldRename{T}"/> does, except one
    /// whose name is a logical field the mapping gives to another column: it is left out, so it never stands in for that field when the mapped
    /// column is missing (a join or a union then refuses the field, never reads the wrong column; FDW-6946).
    /// </summary>
    /// <param name="ctx">The execution context, for its logger.</param>
    /// <param name="schema">The schema the source's records carry, in the store's names.</param>
    /// <param name="records">The source's records.</param>
    /// <param name="fieldMappings">The source's mappings, logical name to physical name.</param>
    /// <param name="sourceName">The source, for the log.</param>
    /// <returns>The schema in logical names and the records pointed at it.</returns>
    internal static (RecordSchema Schema, List<DataRecord> Records) RenameToLogical(
        DataSetExecutionContext ctx,
        RecordSchema schema,
        IReadOnlyList<DataRecord> records,
        IReadOnlyDictionary<string, string> fieldMappings,
        string sourceName)
    {
        var physicalToLogical = PhysicalToLogical(fieldMappings);
        DataGatewayLogger<DataSetExecutionContext>.ApplyingFieldRename(ctx.Logger.ForOwner<DataSetExecutionContext>(), physicalToLogical.Count, sourceName);

        var mappedLogical = new HashSet<string>(fieldMappings.Keys, StringComparer.OrdinalIgnoreCase);
        var fields = new List<Fdw.Data.Abstractions.IDataField>(schema.FieldCount);
        var kept = new List<int>(schema.FieldCount);
        for (var ordinal = 0; ordinal < schema.FieldCount; ordinal++)
        {
            var field = schema.Fields[ordinal];
            if (physicalToLogical.TryGetValue(field.Name, out var logical))
                fields.Add(new RenamedDataField(field, logical));
            else if (!mappedLogical.Contains(field.Name))
                fields.Add(field);
            else
                continue;
            kept.Add(ordinal);
        }

        var logicalSchema = new RecordSchema(fields);
        var renamed = new List<DataRecord>(records.Count);
        foreach (var record in records)
        {
            renamed.Add(new DataRecord(logicalSchema, [.. kept.Select(ordinal => record.Values[ordinal])]));
        }

        return (logicalSchema, renamed);
    }

    /// <summary>
    /// The attached transformation chains of every field across <paramref name="sources"/>, keyed by
    /// logical field name (FDW-877). A data set's logical field names are unique across its sources.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>> ResolveChains(
        DataSetExecutionContext ctx, IEnumerable<DataSetSourceConfiguration> sources, CancellationToken cancellationToken)
    {
        var merged = new Dictionary<string, IReadOnlyList<ResolvedFieldTransformation>>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            var chains = await ctx.FieldTransformations.ForSource(source, cancellationToken).ConfigureAwait(false);
            if (!chains.HasSucceeded(out var chainsValue))
                return chains;

            foreach (var (field, chain) in chainsValue!)
                merged[field] = chain;
        }

        return Result<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>.Succeeded(merged);
    }

    /// <summary>
    /// Runs each field's attached transformation chain (FDW-877) over every row, in chain order, after
    /// the physical-to-logical rename. A field the read did not select is left alone. Any link that
    /// fails fails the read: returning the untransformed value would present raw data as transformed.
    /// </summary>
    [ReturnsResultCodes(31008)]
    [ReturnsCodesOfArgument(nameof(sourceResult))]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static async Task<Result<T>> ApplyFieldTransformations<T>(
        DataSetExecutionContext ctx,
        Result<T> sourceResult,
        IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>> chains,
        string sourceName,
        CancellationToken cancellationToken)
    {
        if (!sourceResult.HasSucceeded(out var source) || source == null || chains.Count == 0)
            return sourceResult;
        if (source is string || source is not System.Collections.IEnumerable enumerable)
            return sourceResult;

        var now = DateTimeOffset.UtcNow;
        var rows = new List<Dictionary<string, object?>>();
        foreach (var item in enumerable)
        {
            if (item == null) continue;
            var dictResult = ObjectToDictionary(item, ctx.Logger);
            if (!dictResult.HasSucceeded(out var dict))
                return dictResult.PassUp<T>();

            var row = dict!;
            foreach (var (field, chain) in chains)
            {
                if (!row.TryGetValue(field, out var value))
                    continue;

                var transformed = await RunChain(ctx, field, chain, value, row, now, cancellationToken).ConfigureAwait(false);
                if (!transformed.HasSucceeded(out var transformedValue))
                    return transformed.PassUp<T>();

                row[field] = transformedValue;
            }

            rows.Add(row);
        }

        FieldMappingTransformationResolverLog<DataSetExecutionContext>.Applied(ctx.Logger.ForOwner<DataSetExecutionContext>(), chains.Count, rows.Count, sourceName);
        return ConvertDictionariesToType<T>(ctx, rows);
    }

    /// <summary>
    /// The <see cref="DataRecord"/> form of <see cref="ApplyFieldTransformations{T}"/>, for the federated
    /// strategy, which joins sources in memory as records. A record is immutable, so each one with a
    /// transformed field is rebuilt over the same schema.
    /// </summary>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static async Task<Result<List<DataRecord>>> ApplyFieldTransformations(
        DataSetExecutionContext ctx,
        List<DataRecord> records,
        IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>> chains,
        string dataSetName,
        CancellationToken cancellationToken)
    {
        if (chains.Count == 0)
            return Result<List<DataRecord>>.Succeeded(records);

        var now = DateTimeOffset.UtcNow;
        var output = new List<DataRecord>(records.Count);
        foreach (var record in records)
        {
            var values = record.Values.ToArray();
            var current = record.ToDictionary();
            foreach (var (field, chain) in chains)
            {
                var ordinal = record.Schema.GetFieldOrdinal(field);
                if (ordinal < 0)
                    continue;

                var transformed = await RunChain(ctx, field, chain, values[ordinal], current, now, cancellationToken).ConfigureAwait(false);
                if (!transformed.HasSucceeded(out var transformedValue))
                    return transformed.PassUp<List<DataRecord>>();

                values[ordinal] = transformedValue;
            }

            output.Add(new DataRecord(record.Schema, values));
        }

        FieldMappingTransformationResolverLog<DataSetExecutionContext>.Applied(ctx.Logger.ForOwner<DataSetExecutionContext>(), chains.Count, output.Count, dataSetName);
        return Result<List<DataRecord>>.Succeeded(output);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static async Task<Result<object?>> RunChain(
        DataSetExecutionContext ctx,
        string field,
        IReadOnlyList<ResolvedFieldTransformation> chain,
        object? value,
        IReadOnlyDictionary<string, object?> currentRecord,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var link in chain)
        {
            var transformed = await link.Operation.Transform(
                value,
                new TransformationContext
                {
                    Parameters = link.Parameters,
                    CurrentRecord = currentRecord,
                    ExecutionTimestamp = now,
                    OperatingDate = DateOnly.FromDateTime(now.UtcDateTime),
                    CancellationToken = cancellationToken,
                },
                cancellationToken).ConfigureAwait(false);
            if (!transformed.HasSucceeded(out var transformedValue))
                return transformed.Caused(FieldMappingTransformationResolverLog<DataSetExecutionContext>.TransformFailed(ctx.Logger.ForOwner<DataSetExecutionContext>(), link.Name, field)).WithoutValue().PassUp<object?>();

            value = transformedValue;
        }

        return value is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(value);
    }

    /// <summary>
    /// Applies calculated fields (expressions/calculators defined on DataSetFieldConfiguration) to each
    /// row in the result. Only operates on row-enumerable T values; non-collection types return a
    /// failure result.
    /// </summary>
    [ReturnsResultCodes(31008)]
    [ReturnsCodesOfArgument(nameof(sourceResult))]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsResultCodeRange(60000, 69999)]
    internal static Result<T> ApplyCalculatedFields<T>(
        DataSetExecutionContext ctx,
        Result<T> sourceResult,
        List<DataSetFieldConfiguration> calculatedFields,
        string dataSetName)
    {
        if (!sourceResult.HasSucceeded(out var source) || source == null)
            return sourceResult;

        if (source is not System.Collections.IEnumerable enumerable)
            return Failure.From(DataGatewayLogger<DataSetExecutionContext>.CalculatedResultConversionFailed(ctx.Logger.ForOwner<DataSetExecutionContext>(), typeof(T).Name));

        var enriched = ProcessRowsWithCalculatedFields(ctx, enumerable, calculatedFields, dataSetName);
        if (!enriched.HasSucceeded(out var rows) || rows is null)
            return enriched.PassUp<T>();

        DataGatewayLogger<DataSetExecutionContext>.CalculatedFieldsApplied(ctx.Logger.ForOwner<DataSetExecutionContext>(), rows.Count, 0);
        return ConvertDictionariesToType<T>(ctx, rows);
    }

    [ReturnsResultCodes(31008, 91003, 91010)]
    internal static Result<List<Dictionary<string, object?>>> ProcessRowsWithCalculatedFields(
        DataSetExecutionContext ctx,
        System.Collections.IEnumerable enumerable,
        List<DataSetFieldConfiguration> calculatedFields,
        string dataSetName)
    {
        var enrichedResults = new List<Dictionary<string, object?>>();

        foreach (var item in enumerable)
        {
            if (item == null) continue;

            var dictResult = ObjectToDictionary(item, ctx.Logger);
            if (!dictResult.HasSucceeded(out var dictResultValue))
                return dictResult.Chain(DataServiceResultCodes.ByName("ObjectConversionFailed"), ctx.Logger).PassUp<List<Dictionary<string, object?>>>();

            var dict = dictResultValue!;
            var schema = CreateSchemaFromDictionary(dict);
            var row = DataRow.FromDictionary(schema, dict);

            foreach (var calcField in calculatedFields)
            {
                if (calcField.Calculator == null) continue;
                try
                {
                    dict[calcField.Name] = calcField.Calculator(row);
                }
                catch (Exception ex)
                {
                    return Failure.From(DataGatewayLogger<DataSetExecutionContext>.CalculatedFieldFailed(ctx.Logger.ForOwner<DataSetExecutionContext>(), calcField.Name, dataSetName, ex.Message));
                }
            }

            enrichedResults.Add(dict);
        }

        return Result<List<Dictionary<string, object?>>>.Succeeded(enrichedResults);
    }

    [ReturnsResultCodes(31008)]
    internal static Result<Dictionary<string, object?>> ObjectToDictionary(object obj, ILogger logger)
    {
        if (obj is IDataRow row)
            return Result<Dictionary<string, object?>>.Succeeded(new Dictionary<string, object?>(row.AsDictionary(), StringComparer.OrdinalIgnoreCase));

        if (obj is Dictionary<string, object?> dict)
            return Result<Dictionary<string, object?>>.Succeeded(new Dictionary<string, object?>(dict, StringComparer.OrdinalIgnoreCase));

        var mapper = PocoMapperCollection.ByName(obj.GetType().Name);
        if (mapper == PocoMapperCollection.NotFound)
            return Failure.From(DataServiceResultCodes.ByName("MapperNotFound"), logger,
                ResultDetails.Create("TypeName", obj.GetType().Name));

        return Result<Dictionary<string, object?>>.Succeeded(new Dictionary<string, object?>(mapper.MapToParameters(obj), StringComparer.OrdinalIgnoreCase));
    }

    internal static IReadOnlyList<IDataRow> DictionariesToRows(List<Dictionary<string, object?>> dictionaries)
        => DataRow.FromDictionaries(dictionaries.ConvertAll(d => (IDictionary<string, object?>)d));

    internal static DataSchema CreateSchemaFromDictionary(Dictionary<string, object?> dict)
    {
        var fields = dict.Select((kvp, index) => new SchemaField(
            kvp.Key,
            kvp.Value?.GetType() ?? UntypedValue.ClrType,
            index)).ToList();

        return DataSchema.FromFields(fields);
    }

    [ReturnsResultCodes(31008)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsResultCodeRange(60000, 69999)]
    internal static Result<T> ConvertDictionariesToType<T>(DataSetExecutionContext ctx, List<Dictionary<string, object?>> dictionaries)
    {
        var targetType = typeof(T);

        if (!targetType.IsGenericType)
            return Failure.From(DataGatewayLogger<DataSetExecutionContext>.CalculatedResultConversionFailed(ctx.Logger.ForOwner<DataSetExecutionContext>(), targetType.Name));

        var genericDef = targetType.GetGenericTypeDefinition();
        if (genericDef != typeof(IEnumerable<>) && genericDef != typeof(List<>) && genericDef != typeof(ICollection<>))
            return Failure.From(DataGatewayLogger<DataSetExecutionContext>.CalculatedResultConversionFailed(ctx.Logger.ForOwner<DataSetExecutionContext>(), targetType.Name));

        var itemType = targetType.GetGenericArguments()[0];

        if (itemType == typeof(IDataRow) || itemType == typeof(DataRow))
            return Result<T>.Succeeded((T)(object)DictionariesToRows(dictionaries));

        if (itemType == typeof(Dictionary<string, object?>) || itemType == typeof(IDictionary<string, object?>))
            return Result<T>.Succeeded((T)(object)dictionaries);

        if (itemType == typeof(object))
            return Result<T>.Succeeded((T)(object)dictionaries.AsEnumerable());

        return ConvertToPocos<T>(dictionaries, itemType, ctx.Logger);
    }

    [ReturnsResultCodes(31008)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsResultCodeRange(60000, 69999)]
    internal static Result<T> ConvertToPocos<T>(List<Dictionary<string, object?>> dictionaries, Type itemType, ILogger logger)
    {
        var mapper = PocoMapperCollection.ByName(itemType.Name);
        if (mapper == PocoMapperCollection.NotFound)
            return Failure.From(DataServiceResultCodes.ByName("MapperNotFound"), logger,
                ResultDetails.Create("TypeName", itemType.Name));

        var list = mapper.CreateList();
        foreach (var dict in dictionaries)
        {
            var itemResult = mapper.MapFromDictionary(dict, logger);
            if (itemResult.IsFailure)
                return itemResult.Chain(DataServiceResultCodes.ByName("PocoMappingFailed"),
                    logger, ResultDetails.Create("TypeName", itemType.Name, "Reason", itemResult.FailureReason().Message)).PassUp<T>();
            // A result that is neither a success nor a failure is a cancel: it passes up whole, never as this failure (FDW-6064).
            if (!itemResult.HasSucceeded(out var item))
                return itemResult.PassUp<T>();
            list.Add(item!);
        }

        return Result<T>.Succeeded((T)list);
    }
}
