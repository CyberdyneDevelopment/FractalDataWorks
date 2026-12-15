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
    internal static IGenericResult<DataSetReach> SourceReach(IGenericConfiguration dataSet, string kind, ILogger logger)
        => dataSet is IDataSetImplementationConfiguration config
            ? GenericResult<DataSetReach>.Success(DataSetSourceReach.Of(config))
            : ReachKindMismatch(dataSet, kind, logger);

    /// <summary>The refusal of a kind asked what a run reaches through a record that is not one of its own (FDW-8269).</summary>
    /// <param name="dataSet">The record asked about.</param>
    /// <param name="kind">The kind asked.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns><c>DataSetKindMismatch</c>, stating the record's id and the kind.</returns>
    internal static IGenericResult<DataSetReach> ReachKindMismatch(IGenericConfiguration dataSet, string kind, ILogger logger)
        => GenericResult<DataSetReach>.Failure(
            DataServiceResultCodes.ByName("DataSetKindMismatch"), logger, ResultDetails.Create("dataSet", dataSet.Id.ToString("D"), "kind", kind));

    /// <summary>Refuses a run whose configuration is not of the kind that runs it.</summary>
    /// <param name="ctx">The execution context.</param>
    /// <param name="kind">The kind that was asked to run the data set.</param>
    /// <typeparam name="T">The result type the failure is returned as.</typeparam>
    /// <returns>The failure.</returns>
    internal static IGenericResult<T> KindMismatch<T>(DataSetExecutionContext ctx, string kind)
        => GenericResult<T>.Failure(
            DataServiceResultCodes.ByName("DataSetKindMismatch"), ctx.Logger,
            ResultDetails.Create("dataSet", ctx.Config.Name, "kind", kind));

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
    internal static IGenericResult<T> ApplyFieldRename<T>(
        DataSetExecutionContext ctx,
        IGenericResult<T> sourceResult,
        IReadOnlyDictionary<string, string> fieldMappings,
        string sourceName)
    {
        if (!sourceResult.IsSuccess || sourceResult.Value == null)
            return sourceResult;

        if (sourceResult.Value is string)
            return sourceResult;
        if (sourceResult.Value is not System.Collections.IEnumerable enumerable)
            return sourceResult;

        var physicalToLogical = PhysicalToLogical(fieldMappings);

        DataGatewayLogger.ApplyingFieldRename(ctx.Logger, physicalToLogical.Count, sourceName);

        var renamedRows = new List<Dictionary<string, object?>>();
        foreach (var item in enumerable)
        {
            if (item == null) continue;
            var dictResult = ObjectToDictionary(item, ctx.Logger);
            if (!dictResult.IsSuccess) continue;

            var original = dictResult.Value!;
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
        DataGatewayLogger.ApplyingFieldRename(ctx.Logger, physicalToLogical.Count, sourceName);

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
    internal static async Task<IGenericResult<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>> ResolveChains(
        DataSetExecutionContext ctx, IEnumerable<DataSetSourceConfiguration> sources, CancellationToken cancellationToken)
    {
        var merged = new Dictionary<string, IReadOnlyList<ResolvedFieldTransformation>>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            var chains = await ctx.FieldTransformations.ForSource(source, cancellationToken).ConfigureAwait(false);
            if (chains.IsFailure)
                return chains;

            foreach (var (field, chain) in chains.Value!)
                merged[field] = chain;
        }

        return GenericResult<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>.Success(merged);
    }

    /// <summary>
    /// Runs each field's attached transformation chain (FDW-877) over every row, in chain order, after
    /// the physical-to-logical rename. A field the read did not select is left alone. Any link that
    /// fails fails the read: returning the untransformed value would present raw data as transformed.
    /// </summary>
    internal static async Task<IGenericResult<T>> ApplyFieldTransformations<T>(
        DataSetExecutionContext ctx,
        IGenericResult<T> sourceResult,
        IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>> chains,
        string sourceName,
        CancellationToken cancellationToken)
    {
        if (!sourceResult.IsSuccess || sourceResult.Value == null || chains.Count == 0)
            return sourceResult;
        if (sourceResult.Value is string || sourceResult.Value is not System.Collections.IEnumerable enumerable)
            return sourceResult;

        var now = DateTimeOffset.UtcNow;
        var rows = new List<Dictionary<string, object?>>();
        foreach (var item in enumerable)
        {
            if (item == null) continue;
            var dictResult = ObjectToDictionary(item, ctx.Logger);
            if (!dictResult.IsSuccess)
                return dictResult.ToNewResult<T>();

            var row = dictResult.Value!;
            foreach (var (field, chain) in chains)
            {
                if (!row.TryGetValue(field, out var value))
                    continue;

                var transformed = await RunChain(ctx, field, chain, value, row, now, cancellationToken).ConfigureAwait(false);
                if (transformed.IsFailure)
                    return transformed.ToNewResult<T>();

                row[field] = transformed.Value;
            }

            rows.Add(row);
        }

        FieldMappingTransformationResolverLog.Applied(ctx.Logger, chains.Count, rows.Count, sourceName);
        return ConvertDictionariesToType<T>(ctx, rows);
    }

    /// <summary>
    /// The <see cref="DataRecord"/> form of <see cref="ApplyFieldTransformations{T}"/>, for the federated
    /// strategy, which joins sources in memory as records. A record is immutable, so each one with a
    /// transformed field is rebuilt over the same schema.
    /// </summary>
    internal static async Task<IGenericResult<List<DataRecord>>> ApplyFieldTransformations(
        DataSetExecutionContext ctx,
        List<DataRecord> records,
        IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>> chains,
        string dataSetName,
        CancellationToken cancellationToken)
    {
        if (chains.Count == 0)
            return GenericResult<List<DataRecord>>.Success(records);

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
                if (transformed.IsFailure)
                    return transformed.ToNewResult<List<DataRecord>>();

                values[ordinal] = transformed.Value;
            }

            output.Add(new DataRecord(record.Schema, values));
        }

        FieldMappingTransformationResolverLog.Applied(ctx.Logger, chains.Count, output.Count, dataSetName);
        return GenericResult<List<DataRecord>>.Success(output);
    }

    private static async Task<IGenericResult<object?>> RunChain(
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
            if (transformed.IsFailure)
                return GenericResult<object?>.Failure(FieldMappingTransformationResolverLog.TransformFailed(ctx.Logger, link.Name, field));

            value = transformed.Value;
        }

        return GenericResult<object?>.Success(value);
    }

    /// <summary>
    /// Applies calculated fields (expressions/calculators defined on DataSetFieldConfiguration) to each
    /// row in the result. Only operates on row-enumerable T values; non-collection types return a
    /// failure result.
    /// </summary>
    internal static IGenericResult<T> ApplyCalculatedFields<T>(
        DataSetExecutionContext ctx,
        IGenericResult<T> sourceResult,
        List<DataSetFieldConfiguration> calculatedFields,
        string dataSetName)
    {
        if (!sourceResult.IsSuccess || sourceResult.Value == null)
            return sourceResult;

        if (sourceResult.Value is not System.Collections.IEnumerable enumerable)
            return GenericResult<T>.Failure(DataGatewayLogger.CalculatedResultConversionFailed(ctx.Logger, typeof(T).Name));

        var enrichedResults = ProcessRowsWithCalculatedFields(ctx, enumerable, calculatedFields, dataSetName, out var rowCount);
        if (enrichedResults == null)
            return GenericResult<T>.Failure(DataServiceResultCodes.ByName("ObjectConversionFailed"), ctx.Logger);

        DataGatewayLogger.CalculatedFieldsApplied(ctx.Logger, rowCount, 0);
        return ConvertDictionariesToType<T>(ctx, enrichedResults);
    }

    internal static List<Dictionary<string, object?>>? ProcessRowsWithCalculatedFields(
        DataSetExecutionContext ctx,
        System.Collections.IEnumerable enumerable,
        List<DataSetFieldConfiguration> calculatedFields,
        string dataSetName,
        out int rowCount)
    {
        var enrichedResults = new List<Dictionary<string, object?>>();
        rowCount = 0;

        foreach (var item in enumerable)
        {
            if (item == null) continue;

            var dictResult = ObjectToDictionary(item, ctx.Logger);
            if (!dictResult.IsSuccess)
                return null;

            var dict = dictResult.Value!;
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
                    DataGatewayLogger.CalculatedFieldFailed(ctx.Logger, calcField.Name, dataSetName, ex.Message);
                }
            }

            enrichedResults.Add(dict);
            rowCount++;
        }

        return enrichedResults;
    }

    internal static IGenericResult<Dictionary<string, object?>> ObjectToDictionary(object obj, ILogger logger)
    {
        if (obj is IDataRow row)
            return GenericResult<Dictionary<string, object?>>.Success(
                new Dictionary<string, object?>(row.AsDictionary(), StringComparer.OrdinalIgnoreCase));

        if (obj is Dictionary<string, object?> dict)
            return GenericResult<Dictionary<string, object?>>.Success(
                new Dictionary<string, object?>(dict, StringComparer.OrdinalIgnoreCase));

        var mapper = PocoMapperCollection.ByName(obj.GetType().Name);
        if (mapper == PocoMapperCollection.NotFound)
            return GenericResult<Dictionary<string, object?>>.Failure(
                DataServiceResultCodes.ByName("MapperNotFound"),
                logger,
                ResultDetails.Create("TypeName", obj.GetType().Name));

        return GenericResult<Dictionary<string, object?>>.Success(
            new Dictionary<string, object?>(mapper.MapToParameters(obj), StringComparer.OrdinalIgnoreCase));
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

    internal static IGenericResult<T> ConvertDictionariesToType<T>(DataSetExecutionContext ctx, List<Dictionary<string, object?>> dictionaries)
    {
        var targetType = typeof(T);

        if (!targetType.IsGenericType)
            return GenericResult<T>.Failure(DataGatewayLogger.CalculatedResultConversionFailed(ctx.Logger, targetType.Name));

        var genericDef = targetType.GetGenericTypeDefinition();
        if (genericDef != typeof(IEnumerable<>) && genericDef != typeof(List<>) && genericDef != typeof(ICollection<>))
            return GenericResult<T>.Failure(DataGatewayLogger.CalculatedResultConversionFailed(ctx.Logger, targetType.Name));

        var itemType = targetType.GetGenericArguments()[0];

        if (itemType == typeof(IDataRow) || itemType == typeof(DataRow))
            return GenericResult<T>.Success((T)(object)DictionariesToRows(dictionaries));

        if (itemType == typeof(Dictionary<string, object?>) || itemType == typeof(IDictionary<string, object?>))
            return GenericResult<T>.Success((T)(object)dictionaries);

        if (itemType == typeof(object))
            return GenericResult<T>.Success((T)(object)dictionaries.AsEnumerable());

        return ConvertToPocos<T>(dictionaries, itemType, ctx.Logger);
    }

    internal static IGenericResult<T> ConvertToPocos<T>(List<Dictionary<string, object?>> dictionaries, Type itemType, ILogger logger)
    {
        var mapper = PocoMapperCollection.ByName(itemType.Name);
        if (mapper == PocoMapperCollection.NotFound)
            return GenericResult<T>.Failure(
                DataServiceResultCodes.ByName("MapperNotFound"),
                logger,
                ResultDetails.Create("TypeName", itemType.Name));

        var list = mapper.CreateList();
        foreach (var dict in dictionaries)
        {
            var itemResult = mapper.MapFromDictionary(dict, logger);
            if (!itemResult.IsSuccess)
                return GenericResult<T>.Failure(
                    DataServiceResultCodes.ByName("PocoMappingFailed"),
                    logger,
                    ResultDetails.Create("TypeName", itemType.Name, "Reason", itemResult.FailureReason().Message));
            list.Add(itemResult.Value!);
        }

        return GenericResult<T>.Success((T)list);
    }
}
