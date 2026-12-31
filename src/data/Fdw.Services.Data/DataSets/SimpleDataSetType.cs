using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Schema;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using IDataField = Fdw.Data.DataSets.Abstractions.IDataField;
using Fdw.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Single-source dataset strategy: a direct pull from one source (with field rename and calculated
/// fields), and the writable sink path (Insert/Update/Delete forwarded verbatim to
/// the one source's container).
/// </summary>
/// <remarks>
/// Why: registered as the <c>"Simple"</c> member of <see cref="DataSetTypes"/>; selected when a
/// dataset's authored <c>Implementation</c> is <c>"Simple"</c>. The type option is a module-init
/// singleton with a parameterless constructor and no DI — it is stateless and reads everything it needs
/// for one execution from the <see cref="DataSetExecutionContext"/>.
/// <para>
/// A source that does not filter (<see cref="DataSetSourceConfiguration.SupportsPredicatePushdown"/> is off) is asked without the filter, and its rows are
/// filtered here (FDW-10312). A write is not judged by the setting: whether a write's filter can be kept is the connection's to say, and one that cannot refuses it.
/// </para>
/// </remarks>
[TypeOption(typeof(DataSetTypes), "Simple")]
public sealed class SimpleDataSetType : DataSetTypeBase, IStreamingDataSetType, IRowBatchesDataSetType
{
    /// <summary>Initializes a new instance of the <see cref="SimpleDataSetType"/> class.</summary>
    public SimpleDataSetType()
        : base("Simple", "Single-source dataset (direct pull; also the writable sink)",
            typeof(object), Array.Empty<IDataField>(), category: "DataSetStrategy")
    {
    }

    /// <inheritdoc />
    public override IDataQuery CreateQuery() => new DataQueryBuilder<object>(Name);

    /// <inheritdoc />
    /// <remarks>
    /// A single source pushes ordering and paging into the store's own query. An aggregated Simple
    /// set does not: the aggregate translator takes no paging, so callers must still check for
    /// aggregates (FDW-876).
    /// </remarks>
    public override bool PagesInStore => true;

    /// <inheritdoc />
    /// <remarks>One source, one query: a grouping is that query's GROUP BY, when the source's connection runs one.</remarks>
    public override bool AggregatesInStore => true;

    /// <inheritdoc />
    public override bool ConvertsToGraph => true;

    /// <inheritdoc/>
    /// <remarks>A read takes each source from the data store it states, on that store's connection (FDW-8247, FDW-8269).</remarks>
    [ReturnsResultCodes(60003)]
    public override Result<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger) => DataSetExecutionHelpers.SourceReach(dataSet, Name, logger);

    /// <inheritdoc/>
    /// <remarks>A load writes a data set's one source the same way (<c>LoadTargetResolver.ForDataSet</c>); it refuses a data set with more than one.</remarks>
    [ReturnsResultCodes(60003)]
    public override Result<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger) => DataSetExecutionHelpers.SourceReach(dataSet, Name, logger);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<T>> Execute<T>(
        IDataSetExecutionContext context, IDataCommand command, CancellationToken ct = default)
    {
        if (context is not DataSetExecutionContext ctx)
            return Failure.From(DataServiceResultCodes.ByName("DataSetConfigurationRequired"), context.Logger);

        var logger = ctx.Logger.ForOwner<SimpleDataSetType>();
        var sources = ctx.Config.Sources;
        if (sources is null || sources.Count == 0)
            return Failure.From(DataGatewayLogger<SimpleDataSetType>.DataSetNoSources(logger, ctx.Config.Name));

        var isWrite = command is IDataCommandWithInput or DeleteCommand;

        if (sources.Count != 1)
        {
            return isWrite
                ? Failure.From(DataGatewayLogger<SimpleDataSetType>.DataSetWriteRequiresSingleSource(logger, command.GetType().Name, ctx.Config.Name, sources.Count))
                : Failure.From(DataGatewayLogger<SimpleDataSetType>.DataSetValidationFailed(logger, ctx.Config.Name, $"Simple dataset requires exactly one source but has {sources.Count}"));
        }

        DataGatewayLogger<SimpleDataSetType>.ExecutingSimpleDataSet(logger, ctx.Config.Name);
        var sourceConfig = sources[0];

        if (!isWrite)
            return await ExecuteRead<T>(ctx, command, sourceConfig, ct).ConfigureAwait(false);

        // A write through a data set with its own filters touches only the rows they keep (FDW-5069).
        var write = DataSetWriteScope.For(ctx, command, ResolveFieldMappingsForSource(ctx, sourceConfig), sourceConfig.SourceName);
        return !write.HasSucceeded(out var writeValue) || writeValue is not { } scoped
            ? write.PassUp<T>()
            : await ExecuteSourceQuery<T>(ctx, scoped, sourceConfig, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The one source's connection opens a cursor over the caller's filter and order in the store's names, with no paging; each batch of
    /// its rows is shaped as a page of the data set is (renames, field transformations, calculated fields), so a streamed row is the row a
    /// page would carry (FDW-4911). A read that aggregates, a data set that does not have exactly one source, or a source whose connection
    /// opens no cursor cannot be streamed, and the answer says so with no source.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IRecordSource<DataRecord>?>> OpenStream(
        DataSetExecutionContext context, IDataCommand command, int batchSize, CancellationToken cancellationToken = default)
    {
        return BatchShapedRecordSource.AsRecordSource(await Open(context, command, null, batchSize, cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<BatchShapedRecordSource?>> IRowBatchesDataSetType.OpenBatches(
        DataSetExecutionContext context, IQueryCommand command, int batchSize, CancellationToken cancellationToken)
        => Open(context, command, command.Paging, batchSize, cancellationToken);

    // The one source's rows, from the row the page begins at when the source is a database and a page is given.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<BatchShapedRecordSource?>> Open(
        DataSetExecutionContext context, IDataCommand command, IPagingExpression? from, int batchSize, CancellationToken cancellationToken)
    {
        var (answer, plan) = StreamQuery(context, command);
        if (plan is null)
            return answer.IsSuccess ? Result<BatchShapedRecordSource?>.NoValue() : answer.PassUp<BatchShapedRecordSource?>();

        var opened = await OpenRows(context, plan, from, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var source))
            return opened.PassUp<BatchShapedRecordSource?>();

        if (source is null)
            return Result<BatchShapedRecordSource?>.NoValue();

        DataGatewayLogger<SimpleDataSetType>.ExecutingSimpleDataSet(context.Logger.ForOwner<SimpleDataSetType>(), context.Config.Name);
        IRecordSource<DataRecord> narrowed = source.Returned.Count > 0 ? new NarrowedRecordSource(source.Rows, source.Returned) : source.Rows;
        return Result<BatchShapedRecordSource?>.Succeeded(new BatchShapedRecordSource(
            StableRead.DataSetSchema(context.Config),
            narrowed,
            (batch, ct) => ShapeRows<IEnumerable<Dictionary<string, object?>>>(
                context, Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(batch), plan.Mappings, plan.Source, ct),
            batchSize) { Continues = source.Continues });
    }

    // What a stream of the one source reads, or, with no plan, the answer when there is none to read: the caller's filter and order in the store's names,
    // no paging. A write, more than one source or an aggregating read cannot be streamed; a filter that cannot be translated fails.
    private static (Result<IRecordSource<DataRecord>?> Answer, StreamPlan? Plan) StreamQuery(DataSetExecutionContext context, IDataCommand command)
    {
        if (context.Config.Sources is not { Count: 1 } sources || command is IDataCommandWithInput or DeleteCommand)
            return (Result<IRecordSource<DataRecord>?>.NoValue(), null);

        var sourceConfig = sources[0];
        var fieldMappings = ResolveFieldMappingsForSource(context, sourceConfig);
        var aggregation = ResolveAggregation(context, command, fieldMappings);
        if (!aggregation.Refusal.IsSuccess)
            return (aggregation.Refusal.PassUp<IRecordSource<DataRecord>?>(), null);

        if (aggregation.Aggregation is not null)
            return (Result<IRecordSource<DataRecord>?>.NoValue(), null);

        // The data set's own filter goes with a stream as with a page (FDW-4997).
        var readFilter = DataSetReadFilter.For(context, command);
        if (!readFilter.HasSucceeded(out var readFilterValue))
            return (readFilter.PassUp<IRecordSource<DataRecord>?>(), null);

        var filter = TranslateFilterForSource(context, readFilterValue, fieldMappings, sourceConfig.SourceName);
        if (!filter.Refusal.IsSuccess)
            return (filter.Refusal.PassUp<IRecordSource<DataRecord>?>(), null);

        var ordering = PredicatePushdownAnalyzer.TranslateOrderingToPhysical((command as IQueryCommand)?.Ordering, fieldMappings);
        return (
            Result<IRecordSource<DataRecord>?>.NoValue(),
            FiltersHere(sourceConfig, filter.TranslatedFilter)
                ? new StreamPlan(sourceConfig, fieldMappings, EveryField(ordering), filter.TranslatedFilter!.Root)
                : new StreamPlan(sourceConfig, fieldMappings, new QueryCommand<Dictionary<string, object?>> { Filter = filter.TranslatedFilter, Ordering = ordering }, null));
    }

    // The one source a stream reads, its field mappings, the query it is asked, and the filter its rows are cut by here because the source does not filter.
    private sealed record StreamPlan(
        DataSetSourceConfiguration Source, IReadOnlyDictionary<string, string>? Mappings, QueryCommand<Dictionary<string, object?>> Query, IFilterNode? FilterHere);

    // A source's open rows, under its own names, and the fields a read of it returns (none stated: all of them).
    private sealed record SourceRows(IRecordSource<DataRecord> Rows, List<string> Returned, bool Continues);

    // Whether the rows of this read are filtered here: there is a filter, and the source does not take one (FDW-10312).
    private static bool FiltersHere(DataSetSourceConfiguration source, IFilterExpression? filter) =>
        !source.SupportsPredicatePushdown && filter is { Root: not null };

    // What a source that does not filter is asked: every field, because a cursor gives a field its statement did not select as null, and a filter or an
    // order on it would then be judged on nothing. The fields a read does not return are cut off again after both.
    private static QueryCommand<Dictionary<string, object?>> EveryField(IOrderingExpression? ordering) => new()
    {
        Ordering = ordering,
        ReturnedDatumTypes = [.. DatumTypes.All()],
    };

    // Opens the one source's rows, filtered here when the plan says so; null when its connection opens no cursor. A database is asked to begin where the
    // page does. A connection that groups in its store is one; a file or a remote service hands out its rows from the first.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<SourceRows?>> OpenRows(
        DataSetExecutionContext context, StreamPlan plan, IPagingExpression? from, CancellationToken cancellationToken)
    {
        // A plan that filters here asks for every column and cuts off those a read does not return, so what is judged is the read without them.
        var resolved = await ResolveSource(
            context, plan.Source, plan.FilterHere is null ? plan.Query : new QueryCommand<Dictionary<string, object?>>(), cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<SourceRows?>();

        var (container, connection) = resolvedValue;
        if (connection is not IRecordSourceConnection cursorConnection)
            return Result<SourceRows?>.NoValue();

        var continues = from is not null && plan.FilterHere is null && connection.AggregatesInStore;
        var query = continues && from is { Skip: > 0 }
            ? new QueryCommand<Dictionary<string, object?>> { Filter = plan.Query.Filter, Ordering = plan.Query.Ordering, Paging = from }
            : plan.Query;
        var opened = await cursorConnection.OpenRecordSource(query, container, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue) || openedValue is not { } cursor)
            return opened.PassUp<SourceRows?>();

        return Result<SourceRows?>.Succeeded(new SourceRows(
            plan.FilterHere is { } filter ? new FilteredRecordSource(cursor, filter, context.Config.Name, context.Logger.ForOwner<FilteredRecordSource>()) : cursor,
            StableRead.ReturnedFieldNames(new QueryCommand<Dictionary<string, object?>>(), container),
            continues));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<T>> ExecuteRead<T>(
        DataSetExecutionContext ctx, IDataCommand command, DataSetSourceConfiguration sourceConfig, CancellationToken ct)
    {
        var fieldMappings = ResolveFieldMappingsForSource(ctx, sourceConfig);
        // The data set's own filter ANDed with the caller's: what every read of it is cut by (FDW-4997).
        var readFilter = DataSetReadFilter.For(ctx, command);
        if (!readFilter.HasSucceeded(out var readFilterValue))
            return readFilter.PassUp<T>();

        var filterResult = TranslateFilterForSource(ctx, readFilterValue, fieldMappings, sourceConfig.SourceName);
        if (!filterResult.Refusal.IsSuccess)
            return filterResult.Refusal.PassUp<T>();

        var containerName = GetContainerName(sourceConfig);
        if (containerName == null)
            return Failure.From(DataGatewayLogger<SimpleDataSetType>.SourceNoContainer(ctx.Logger.ForOwner<SimpleDataSetType>(), sourceConfig.SourceName, ctx.Config.Name));

        var plan = ResolveAggregation(ctx, command, fieldMappings);
        if (!plan.Refusal.IsSuccess)
            return plan.Refusal.PassUp<T>();

        // A grouped read orders its groups in the store; every other page follows the order the caller stated, else the data set's keys.
        var ordering = plan.Aggregation is null
            ? DataSetKeyOrder.For(ctx.Config, command, ctx.Logger)
            : ((command as IQueryCommand)?.Ordering) is { } found ? Result<IOrderingExpression?>.Succeeded(found) : Result<IOrderingExpression?>.NoValue();
        if (!ordering.HasSucceeded(out var orderingValue))
            return ordering.PassUp<T>();

        var sourceQuery = SourceQuery<T>(command, orderingValue, filterResult.TranslatedFilter, fieldMappings, plan.Aggregation, plan.GroupMappings);
        if (FiltersHere(sourceConfig, sourceQuery.Filter))
            return await ReadFilteredHere(ctx, sourceQuery, fieldMappings, sourceConfig, ct).ConfigureAwait(false);

        var result = await ExecuteSourceQuery<T>(ctx, sourceQuery, sourceConfig, ct).ConfigureAwait(false);

        return !result.HasSucceeded(out _)
            ? result
            : await ShapeRead(ctx, result, fieldMappings, sourceConfig, plan.Aggregation, plan.GroupMappings, ct).ConfigureAwait(false);
    }

    // A read of a source that does not filter (FDW-10312): its rows come through the connection's cursor, which reads all of them, and are filtered, ordered
    // and paged here, so a page is a page of the rows the filter keeps. A grouped read is refused: the source would group rows the filter leaves out.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<T>> ReadFilteredHere<T>(
        DataSetExecutionContext ctx,
        QueryCommand<T> read,
        IReadOnlyDictionary<string, string>? fieldMappings,
        DataSetSourceConfiguration sourceConfig,
        CancellationToken ct)
    {
        if (read.Aggregation is not null)
        {
            return Failure.From(
                DataServiceResultCodes.ByName("DataSetNotGroupable"), ctx.Logger,
                ResultDetails.Create("dataSet", ctx.Config.Name, "reason", $"its source '{sourceConfig.SourceName}' does not filter rows, so it would group rows the filter leaves out"));
        }

        var opened = await OpenRows(ctx, new StreamPlan(sourceConfig, fieldMappings, EveryField(ordering: null), read.Filter!.Root), from: null, ct).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var source))
            return opened.PassUp<T>();

        if (source is null)
        {
            return Failure.From(
                DataServiceResultCodes.ByName("DataSetNotFilterable"), ctx.Logger,
                ResultDetails.Create("dataSet", ctx.Config.Name, "reason", $"its source '{sourceConfig.SourceName}' does not filter rows, and its connection cannot stream them to be filtered here"));
        }

        var kept = await KeptRows(ctx, source.Rows, ct).ConfigureAwait(false);
        if (!kept.HasSucceeded(out var matching) || matching is null)
            return kept.PassUp<T>();

        var cut = GraphReadShape.Apply(matching, filter: null, read, ctx.Logger);
        if (!cut.HasSucceeded(out var page) || page is null)
            return cut.PassUp<T>();

        var shaped = await ShapeRows<IEnumerable<Dictionary<string, object?>>>(
            ctx,
            Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(OnlyReturned(page, source.Returned)),
            fieldMappings, sourceConfig, ct).ConfigureAwait(false);
        return !shaped.HasSucceeded(out var rows) || rows is null
            ? shaped.PassUp<T>()
            : DataSetExecutionHelpers.ConvertDictionariesToType<T>(ctx, [.. rows]);
    }

    // The rows a filter kept, held to be ordered and paged. They stay under the cap an unpaged read of a data set has; one row more fails the read, never cuts it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<List<Dictionary<string, object?>>>> KeptRows(
        DataSetExecutionContext ctx, IRecordSource<DataRecord> rows, CancellationToken ct)
    {
        await using (rows.ConfigureAwait(false))
        {
            var cap = DataGatewayServiceTypes.UnpagedDataSetRowCap;
            if (cap < 1)
                return Failure.From(
                    DataServiceResultCodes.ByName("UnpagedDataSetRowCapInvalid"), ctx.Logger, ResultDetails.Create("rowCap", cap));

            var kept = new List<Dictionary<string, object?>>();
            await foreach (var record in rows.Read(ct).ConfigureAwait(false))
            {
                if (!record.HasSucceeded(out var read))
                    return record.PassUp<List<Dictionary<string, object?>>>();

                if (kept.Count == cap)
                    return Failure.From(
                        DataServiceResultCodes.ByName("UnpagedDataSetOverRowCap"), ctx.Logger,
                        ResultDetails.Create("dataSet", ctx.Config.Name, "rowCount", $"at least {cap + 1}", "rowCap", cap));

                kept.Add(BatchShapedRecordSource.Row(read));
            }

            return Result<List<Dictionary<string, object?>>>.Succeeded(kept);
        }
    }

    // The rows with the fields a read of the source returns and no other; every field when it states none.
    private static List<Dictionary<string, object?>> OnlyReturned(List<Dictionary<string, object?>> rows, List<string> returned)
    {
        if (returned.Count == 0)
            return rows;

        var kept = new HashSet<string>(returned, StringComparer.OrdinalIgnoreCase);
        return rows.ConvertAll(row => new Dictionary<string, object?>(row.Where(value => kept.Contains(value.Key)), StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The query the source is asked: the caller's filter, order and page in the store's names, plus the aggregation.</summary>
    /// <remarks>
    /// Read through IQueryCommand, not QueryCommand&lt;T&gt;: T is the RESULT type (IEnumerable&lt;IDataRow&gt;), not the
    /// command's row type, so a QueryCommand&lt;T&gt; test never matched and the caller's filter, ordering and paging
    /// were silently dropped (FDW-877). Ordering is translated to physical names exactly as the filter is, so a
    /// sort on a mapped field reaches the store under the column it actually has (FDW-876).
    /// A caller's grouping orders by a group column or an aggregate's output column: only the group columns have a
    /// physical name, and an output column is already the name the caller gave it. A data set's own aggregates are
    /// never paged, as before: the translator used to ignore a page on them, and a reader that pages through one
    /// must keep reading all of it.
    /// </remarks>
    private static QueryCommand<T> SourceQuery<T>(
        IDataCommand command,
        IOrderingExpression? ordering,
        IFilterExpression? translatedFilter,
        IReadOnlyDictionary<string, string>? fieldMappings,
        IAggregationExpression? aggregation,
        IReadOnlyDictionary<string, string>? groupMappings)
    {
        var requested = command as IQueryCommand;
        return new QueryCommand<T>
        {
            Filter = translatedFilter,
            Ordering = PredicatePushdownAnalyzer.TranslateOrderingToPhysical(ordering, groupMappings is null ? fieldMappings : groupMappings),
            Paging = aggregation is not null && groupMappings is null ? null : requested?.Paging,
            Aggregation = aggregation
        };
    }

    /// <summary>The rows a read answers with: shaped into the data set's rows, or, for a grouped read, with its group columns named as the data set names them.</summary>
    /// <remarks>
    /// An aggregated read returns measures rather than rows, so it is not shaped. A caller's grouping returns its
    /// group columns under the store's names: they are given back as the data set's own, and only those columns are
    /// renamed, so an aggregate's output name is never taken for one.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(result))]
    private static async Task<Result<T>> ShapeRead<T>(
        DataSetExecutionContext ctx,
        Result<T> result,
        IReadOnlyDictionary<string, string>? fieldMappings,
        DataSetSourceConfiguration sourceConfig,
        IAggregationExpression? aggregation,
        IReadOnlyDictionary<string, string>? groupMappings,
        CancellationToken ct)
    {
        if (aggregation is null)
            return await ShapeRows(ctx, result, fieldMappings, sourceConfig, ct).ConfigureAwait(false);

        return groupMappings is { Count: > 0 }
            ? DataSetExecutionHelpers.ApplyFieldRename(ctx, result, groupMappings, sourceConfig.SourceName)
            : result;
    }

    /// <summary>
    /// The aggregation a read runs: the data set's own (built from its definitions), or the one the caller's
    /// query carries, with its field names turned into the store's.
    /// </summary>
    /// <remarks>
    /// Both at once is refused: the data set's result is already grouped, and a second grouping over it
    /// would be a different query from either. <c>GroupMappings</c> is set only for the caller's, and holds
    /// the logical-to-physical names of its group columns.
    /// </remarks>
    private static (Result Refusal, IAggregationExpression? Aggregation, IReadOnlyDictionary<string, string>? GroupMappings) ResolveAggregation(
        DataSetExecutionContext ctx, IDataCommand command, IReadOnlyDictionary<string, string>? fieldMappings)
    {
        if (ctx.Config is not ISimpleDataSetConfiguration simple)
            return (DataSetExecutionHelpers.KindMismatch<IAggregationExpression>(ctx, "Simple").WithoutValue(), null, null);

        var requested = (command as IQueryCommand)?.Aggregation;
        var defined = simple.Aggregates is { Count: > 0 };

        if (requested is null)
        {
            if (!defined)
                return (Result.Succeeded(), null, null);

            var built = BuildAggregation(ctx, simple.Aggregates);
            return (built.Refusal, built.Aggregation, null);
        }

        if (defined)
        {
            return (Failure.From(DataServiceResultCodes.ByName("DataSetNotGroupable"), ctx.Logger, ResultDetails.Create("dataSet", ctx.Config.Name, "reason", "it already defines aggregates of its own")), null, null);
        }

        var groupMappings = fieldMappings is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : requested.GroupByFields.Where(fieldMappings.ContainsKey)
                .ToDictionary(g => g, g => fieldMappings[g], StringComparer.OrdinalIgnoreCase);
        return (Result.Succeeded(), ToPhysical(requested, fieldMappings), groupMappings);
    }

    private static AggregationExpression ToPhysical(IAggregationExpression requested, IReadOnlyDictionary<string, string>? fieldMappings) => new()
    {
        GroupByFields = [.. requested.GroupByFields.Select(g => fieldMappings is not null && fieldMappings.TryGetValue(g, out var physical) ? physical : g)],
        Aggregations = requested.Aggregations.ToDictionary(a => a.Key, a => PhysicalMeasure(a.Value, fieldMappings), StringComparer.Ordinal),
        IncludeGroupCount = requested.IncludeGroupCount,
    };

    // A measure is "FUNC(field)" or "FUNC(*)": the field inside is the data set's name for it, and the store
    // is asked for its own column.
    private static string PhysicalMeasure(string measure, IReadOnlyDictionary<string, string>? fieldMappings)
    {
        var open = measure.IndexOf('(', StringComparison.Ordinal);
        var close = measure.AsSpan().LastIndexOf(')');
        if (fieldMappings is null || open <= 0 || close <= open)
            return measure;

        var inner = measure.Substring(open + 1, close - open - 1).Trim();
        return fieldMappings.TryGetValue(inner, out var physical) ? $"{measure.Substring(0, open)}({physical})" : measure;
    }

    /// <summary>
    /// Turns physical source rows into the data set's logical rows, in order: rename to logical
    /// fields, run each field's attached transformation chain (FDW-877), then add calculated fields.
    /// An aggregated read returns measures rather than rows, so it is not shaped.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(result))]
    private static async Task<Result<T>> ShapeRows<T>(
        DataSetExecutionContext ctx,
        Result<T> result,
        IReadOnlyDictionary<string, string>? fieldMappings,
        DataSetSourceConfiguration sourceConfig,
        CancellationToken ct)
    {
        if (!result.HasSucceeded(out var rows))
            return result;

        if (fieldMappings != null && fieldMappings.Count > 0 && rows != null)
            result = DataSetExecutionHelpers.ApplyFieldRename(ctx, result, fieldMappings, sourceConfig.SourceName);

        var chains = await DataSetExecutionHelpers.ResolveChains(ctx, [sourceConfig], ct).ConfigureAwait(false);
        if (!chains.HasSucceeded(out var chainsValue))
            return chains.PassUp<T>();
        if (chainsValue!.Count > 0 && result.HasSucceeded(out var renamedRows) && renamedRows != null)
            result = await DataSetExecutionHelpers.ApplyFieldTransformations(ctx, result, chainsValue, sourceConfig.SourceName, ct).ConfigureAwait(false);

        var calculatedFields = ctx.Config.Fields.Where(f => f.IsCalculated).ToList();
        if (calculatedFields.Count > 0 && result.HasSucceeded(out var transformedRows) && transformedRows != null)
        {
            DataGatewayLogger<SimpleDataSetType>.ApplyingCalculatedFields(ctx.Logger.ForOwner<SimpleDataSetType>(), calculatedFields.Count, ctx.Config.Name);
            result = DataSetExecutionHelpers.ApplyCalculatedFields(ctx, result, calculatedFields, ctx.Config.Name);
        }

        return result;
    }

    /// <summary>
    /// Builds an <see cref="AggregationExpression"/> from a dataset's aggregate definitions: the union of
    /// their group-by keys plus one <c>FUNC(field)</c> measure per definition. Fails loud (no fallback)
    /// on an empty group-by element, an empty output column, or an aggregate function that cannot be
    /// pushed down to SQL.
    /// </summary>
    private static (Result Refusal, IAggregationExpression? Aggregation) BuildAggregation(
        DataSetExecutionContext ctx, IEnumerable<DataSetAggregateConfiguration> defs)
    {
        var groupBy = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var measures = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var def in defs.OrderBy(d => d.Ordinal))
        {
            foreach (var raw in def.GroupByFieldNames.Split(','))
            {
                var groupField = raw.Trim();
                if (groupField.Length == 0)
                    return (Failure.From(DataGatewayLogger<SimpleDataSetType>.DataSetValidationFailed(
                        ctx.Logger.ForOwner<SimpleDataSetType>(), ctx.Config.Name, $"Aggregate '{def.AggregateColumnName}' has an empty group-by field.")), null);
                if (seen.Add(groupField))
                    groupBy.Add(groupField);
            }

            if (string.IsNullOrWhiteSpace(def.AggregateColumnName))
                return (Failure.From(DataGatewayLogger<SimpleDataSetType>.DataSetValidationFailed(
                    ctx.Logger.ForOwner<SimpleDataSetType>(), ctx.Config.Name, "An aggregate definition has an empty output column name.")), null);

            var sqlFunc = SqlAggregates.OfAlias(def.AggregateFunctionName);
            if (ReferenceEquals(sqlFunc, SqlAggregates.NotFound))
                return (Failure.From(DataGatewayLogger<SimpleDataSetType>.DataSetValidationFailed(
                    ctx.Logger.ForOwner<SimpleDataSetType>(), ctx.Config.Name, $"Aggregate function '{def.AggregateFunctionName}' is not supported for SQL pushdown.")), null);

            var inner = string.IsNullOrWhiteSpace(def.InputFieldName) ? "*" : def.InputFieldName.Trim();
            measures[def.AggregateColumnName.Trim()] = $"{sqlFunc.Sql}({inner})";
        }

        return (Result.Succeeded(), new AggregationExpression { GroupByFields = groupBy, Aggregations = measures });
    }

    private static IReadOnlyDictionary<string, string>? ResolveFieldMappingsForSource(DataSetExecutionContext ctx, DataSetSourceConfiguration sourceConfig)
    {
        return sourceConfig.FieldMappings.Count > 0 ? sourceConfig.FieldMappings : null;
    }

    private static (Result Refusal, IFilterExpression? TranslatedFilter) TranslateFilterForSource(
        DataSetExecutionContext ctx,
        IFilterExpression? readFilter,
        IReadOnlyDictionary<string, string>? fieldMappings,
        string sourceName)
    {
        if (readFilter is null)
            return (Result.Succeeded(), null);

        var translationResult = ctx.Pushdown.TranslateToPhysical(readFilter, fieldMappings);
        if (translationResult.IsFailure)
        {
            return (translationResult.Caused(DataGatewayLogger<SimpleDataSetType>.FilterTranslationFailed(ctx.Logger.ForOwner<SimpleDataSetType>(), sourceName, translationResult.FailureReason().Message)).PassUp(), null);
        }
        // A result that is neither a success nor a failure is a cancel: it passes up whole, never as this failure (FDW-6064).
        if (!translationResult.HasSucceeded(out var translation))
            return (translationResult.PassUp(), null);

        return (Result.Succeeded(), translation);
    }

    private static string? GetContainerName(DataSetSourceConfiguration source)
        => DataSetExecutionHelpers.GetContainerName(source);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<T>> ExecuteSourceQuery<T>(
        DataSetExecutionContext ctx,
        IDataCommand command,
        DataSetSourceConfiguration sourceConfig,
        CancellationToken ct)
    {
        var resolved = await ResolveSource(ctx, sourceConfig, command, ct).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<T>();

        var (container, connection) = resolvedValue;
        return await RunOnConnection<T>(ctx, connection, container, command, sourceConfig, ct).ConfigureAwait(false);
    }

    // The source's container, judged for the reader of the command (FDW-11100), and the connection its store reaches it by.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<(IDataContainer Container, IDataConnection Connection)>> ResolveSource(
        DataSetExecutionContext ctx, DataSetSourceConfiguration sourceConfig, IDataCommand command, CancellationToken ct)
    {
        var logger = ctx.Logger.ForOwner<SimpleDataSetType>();
        DataGatewayLogger<SimpleDataSetType>.ExecuteSourceQueryEntering(logger, sourceConfig.SourceName, sourceConfig.DataStoreName);

        var containerName = GetContainerName(sourceConfig);
        if (string.IsNullOrEmpty(containerName))
            return Failure.From(DataGatewayLogger<SimpleDataSetType>.SourceContainerBuildFailed(logger, sourceConfig.SourceName));

        var containerResult = await ctx.DataStoreProvider
            .Get(sourceConfig.DataStoreName, sourceConfig.PathValue, containerName, ct)
            .ConfigureAwait(false);
        if (!containerResult.HasSucceeded(out var container))
            return containerResult.Caused(DataGatewayLogger<SimpleDataSetType>.SourceContainerBuildFailed(logger, sourceConfig.SourceName)).WithoutValue().PassUp<(IDataContainer, IDataConnection)>();

        if (container == null)
            return Failure.From(DataGatewayLogger<SimpleDataSetType>.SourceContainerBuildFailed(logger, sourceConfig.SourceName));

        if (container.Parent?.Store?.ConnectionId is not { } connectionId || connectionId == Guid.Empty)
            return Failure.From(DataGatewayLogger<SimpleDataSetType>.ConnectionRetrievalFailed(logger, sourceConfig.DataStoreName,
                    "the container's DataStore carries no ConnectionId"));

        var admission = ContainerReads.Admission(command, container, ctx.Reader, logger);
        if (!admission.IsSuccess)
            return admission.PassUp<(IDataContainer, IDataConnection)>();

        var connectionResult = await ctx.ConnectionProvider.Get(connectionId, ct).ConfigureAwait(false);
        if (!connectionResult.HasSucceeded(out var connection) || connection == null)
            return ConnectionFailures.Caused<(IDataContainer, IDataConnection)>(
                connectionResult.WithoutValue(), DataGatewayLogger<SimpleDataSetType>.ConnectionRetrievalFailed(logger, sourceConfig.DataStoreName, connectionResult.NoValueReason().Message));

        return Result<(IDataContainer, IDataConnection)>.Succeeded((container, connection));
    }

    /// <summary>Sends the command to the source's connection and logs how it went.</summary>
    /// <remarks>
    /// Only a connection that runs a GROUP BY is sent an aggregation: any other would answer with the rows
    /// ungrouped and nothing to say it had not grouped them.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<T>> RunOnConnection<T>(
        DataSetExecutionContext ctx,
        IDataConnection connection,
        IDataContainer container,
        IDataCommand command,
        DataSetSourceConfiguration sourceConfig,
        CancellationToken ct)
    {
        var logger = ctx.Logger.ForOwner<SimpleDataSetType>();
        if (command is IQueryCommand { Aggregation: not null } && !connection.AggregatesInStore)
        {
            return Failure.From(DataServiceResultCodes.ByName("AggregationNotSupportedBySource"), ctx.Logger, ResultDetails.Create("dataSet", ctx.Config.Name, "source", sourceConfig.SourceName));
        }

        var result = await connection.Execute<T>(command, container, ct).ConfigureAwait(false);

        if (result.IsSuccess)
            DataGatewayLogger<SimpleDataSetType>.SourceQueryCompleted(logger, sourceConfig.SourceName, 0);
        else if (result.IsFailure)
            DataGatewayLogger<SimpleDataSetType>.ConnectionRetrievalFailed(logger, sourceConfig.DataStoreName, result.FailureReason().Message);

        return result;
    }

}
