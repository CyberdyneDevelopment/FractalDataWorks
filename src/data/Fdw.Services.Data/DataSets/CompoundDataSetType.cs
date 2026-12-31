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
/// Compound dataset strategy: sources within a SINGLE store (a database) whose join is PUSHED DOWN
/// to the store as one query.
/// </summary>
/// <remarks>
/// Why: registered as the <c>"Compound"</c> member of <see cref="DataSetTypes"/>; selected when a
/// dataset's authored <c>Implementation</c> is <c>"Compound"</c>. The defining property is that the
/// join is performed by the backend (not in memory), so all sources must live in one store.
/// <para>
/// Builds a single <see cref="QueryCommand{T}"/> carrying JOIN expressions and a multi-source
/// projection (each field qualified with its owning container name). The regular QueryTranslator
/// renders this into a pushed-down JOIN SELECT statement. No in-memory join. No fallback.
/// </para>
/// </remarks>
[TypeOption(typeof(DataSetTypes), "Compound")]
public sealed class CompoundDataSetType : DataSetTypeBase, IStreamingDataSetType, IRowBatchesDataSetType
{
    /// <summary>Initializes a new instance of the <see cref="CompoundDataSetType"/> class.</summary>
    public CompoundDataSetType()
        : base("Compound", "Single-store dataset whose join is pushed down to the store",
            typeof(object), Array.Empty<IDataField>(), category: "DataSetStrategy")
    {
    }

    /// <inheritdoc />
    public override IDataQuery CreateQuery() => new DataQueryBuilder<object>(Name);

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
    /// <remarks>
    /// One store, one query: the join, the filter, the order and the page are all that query's (FDW-4991). A page follows the caller's
    /// order with the data set's key fields as a tie-break, else the key fields, so a join that repeats its primary rows still gives every
    /// row one place. Grouping stays refused: the translators take no aggregation over a join.
    /// </remarks>
    public override bool PagesInStore => true;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<T>> Execute<T>(
        IDataSetExecutionContext context, IDataCommand command, CancellationToken ct = default)
    {
        if (context is not DataSetExecutionContext ctx)
            return Failure.From(DataServiceResultCodes.ByName("DataSetConfigurationRequired"), context.Logger);

        if (command is IQueryCommand { Aggregation: not null })
            return Failure.From(DataServiceResultCodes.ByName("DataSetNotGroupable"), ctx.Logger, ResultDetails.Create("dataSet", ctx.Config.Name, "reason", "a Compound data set builds its rows from more than one read, so it has no one query to group"));

        var read = await ReadOf<T>(ctx, command, ct).ConfigureAwait(false);
        return !read.HasSucceeded(out var planned) || planned is null
            ? read.PassUp<T>()
            : await ExecuteCompoundQuery(ctx, planned, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The joined or stacked query is opened once, with the caller's filter and order and no paging, on a connection that opens a cursor; each batch of
    /// its rows is shaped as a page's rows are. No page is cut, so a key an outer join may leave empty repeats and skips nothing. A read that aggregates
    /// and a source whose connection opens no cursor cannot be streamed, and the answer says so with no source.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IRecordSource<DataRecord>?>> OpenStream(
        DataSetExecutionContext context, IDataCommand command, int batchSize, CancellationToken cancellationToken = default)
    {
        if (command is not IQueryCommand { Aggregation: null } query)
            return Result<IRecordSource<DataRecord>?>.NoValue();

        var unpaged = new QueryCommand<Dictionary<string, object?>> { Filter = query.Filter, Ordering = query.Ordering };
        return BatchShapedRecordSource.AsRecordSource(await Open(context, unpaged, batchSize, cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The command is a page's, so a key an outer join may leave empty is refused as a page's is: a read that is given up and goes on at a row needs a key
    /// that identifies the row.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<BatchShapedRecordSource?>> IRowBatchesDataSetType.OpenBatches(
        DataSetExecutionContext context, IQueryCommand command, int batchSize, CancellationToken cancellationToken)
        => command.Aggregation is null ? Open(context, command, batchSize, cancellationToken) : Task.FromResult(Result<BatchShapedRecordSource?>.NoValue());

    // The joined or stacked rows. A database begins where the command's page does, when it has one.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<BatchShapedRecordSource?>> Open(
        DataSetExecutionContext context, IQueryCommand command, int batchSize, CancellationToken cancellationToken)
    {
        var read = await ReadOf<IEnumerable<Dictionary<string, object?>>>(context, command, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var planned) || planned is null)
            return read.PassUp<BatchShapedRecordSource?>();

        var reached = await Reach(context, planned.Query, planned.Primary, planned.PrimaryContainer, cancellationToken).ConfigureAwait(false);
        if (!reached.HasSucceeded(out var place))
            return reached.PassUp<BatchShapedRecordSource?>();

        var (container, connection) = place;
        if (connection is not IRecordSourceConnection cursorConnection)
            return Result<BatchShapedRecordSource?>.NoValue();

        var continues = command.Paging is not null && connection.AggregatesInStore;
        var asked = continues && command.Paging is { Skip: > 0 } ? planned.Query : FromTheFirstRow(planned.Query);
        var opened = await cursorConnection.OpenRecordSource(asked, container, cancellationToken).ConfigureAwait(false);
        return !opened.HasSucceeded(out var cursor) || cursor is null
            ? opened.PassUp<BatchShapedRecordSource?>()
            : Result<BatchShapedRecordSource?>.Succeeded(new BatchShapedRecordSource(
                StableRead.DataSetSchema(context.Config),
                cursor,
                (batch, ct) => ShapeRows(context, Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(batch), ct),
                batchSize) { Continues = continues });
    }

    private static QueryCommand<T> FromTheFirstRow<T>(QueryCommand<T> query) => query.Paging is null
        ? query
        : new QueryCommand<T> { Joins = query.Joins, Unions = query.Unions, Projection = query.Projection, Filter = query.Filter, Ordering = query.Ordering };

    // The one query a read of the set is, and the source whose container it is asked of.
    private sealed record CompoundRead<T>(QueryCommand<T> Query, DataSetSourceConfiguration Primary, string PrimaryContainer);

    // The query of a read, the same for a page and for a stream.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<CompoundRead<T>>> ReadOf<T>(DataSetExecutionContext ctx, IDataCommand command, CancellationToken ct)
    {
        var logger = ctx.Logger.ForOwner<CompoundDataSetType>();
        if (ctx.Config is not ICompoundDataSetConfiguration compound)
            return DataSetExecutionHelpers.KindMismatch<CompoundRead<T>>(ctx, "Compound");

        // Every column the joined query reads is one its mappings name; a set stored before FDW-5022 that leaves one to a guess is refused.
        var mapped = CompoundMappingRules.Validate(compound, ctx.Logger);
        if (!mapped.IsSuccess)
            return mapped.PassUp<CompoundRead<T>>();

        var sources = ctx.Config.Sources;
        if (sources is null || sources.Count == 0)
            return Failure.From(DataGatewayLogger<CompoundDataSetType>.DataSetNoSources(logger, ctx.Config.Name));

        var storeCount = sources.Select(s => s.DataStoreName).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (storeCount > 1)
            return Failure.From(DataGatewayLogger<CompoundDataSetType>.CompoundSourcesSpanStores(logger, ctx.Config.Name, storeCount));

        DataGatewayLogger<CompoundDataSetType>.ExecutingCompoundDataSet(logger, ctx.Config.Name, sources.Count);

        // Primary source is the FROM table: lowest Priority wins (ties keep declaration order).
        var primarySource = sources.OrderBy(s => s.Priority).First();
        var primaryContainerName = DataSetExecutionHelpers.GetContainerName(primarySource);
        if (primaryContainerName == null)
            return Failure.From(DataGatewayLogger<CompoundDataSetType>.SourceNoContainer(logger, primarySource.SourceName, ctx.Config.Name));

        // A stated union stacks the sources' rows in one UNION ALL statement (FDW-6946); CompoundMappingRules checked every source maps every field.
        if (SourceCombinationRules.IsUnion(compound))
            return await UnionReadOf<T>(ctx, command, sources, primarySource, primaryContainerName, ct).ConfigureAwait(false);

        var (owners, ownersRefusal) = FieldOwners(ctx, sources);
        if (!ownersRefusal.IsSuccess) return ownersRefusal.PassUp<CompoundRead<T>>();

        var joinResult = BuildJoinExpressions(ctx, compound.Joins, sources, primaryContainerName);
        if (!joinResult.Refusal.IsSuccess) return joinResult.Refusal.PassUp<CompoundRead<T>>();

        if (KeyOnOptionalSide(ctx, command, owners, compound.Joins, primarySource.SourceName) is { } optionalKey)
            return Failure.From(DataGatewayLogger<CompoundDataSetType>.CompoundKeyOnOptionalSide(logger, ctx.Config.Name, optionalKey));

        var read = ReadExpressions(ctx, command, owners);
        if (!read.Refusal.IsSuccess) return read.Refusal.PassUp<CompoundRead<T>>();

        var sourceQuery = new QueryCommand<T>
        {
            Joins = joinResult.Joins!,
            Projection = Projection(owners),
            Filter = read.Filter,
            Ordering = read.Ordering,
            Paging = (command as IQueryCommand)?.Paging,
        };
        return Result<CompoundRead<T>>.Succeeded(new CompoundRead<T>(sourceQuery, primarySource, primaryContainerName));
    }

    // A union read (FDW-6946): the primary source's columns over its own container, each other source's as a UNION ALL branch, every branch
    // giving the data set's fields in field order under their own names; the filter, order and page apply to the stacked rows by those names.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<CompoundRead<T>>> UnionReadOf<T>(
        DataSetExecutionContext ctx,
        IDataCommand command,
        IList<DataSetSourceConfiguration> sources,
        DataSetSourceConfiguration primarySource,
        string primaryContainerName,
        CancellationToken ct)
    {
        // The store returns the stacked rows with nothing that says which source each came from, so a chain attached to one source's
        // mappings cannot be run on its rows alone: refused, never run on every source's rows (FDW-877, FDW-6946).
        foreach (var source in sources)
        {
            var chains = await ctx.FieldTransformations.ForSource(source, ct).ConfigureAwait(false);
            if (!chains.HasSucceeded(out var chainsValue))
                return chains.PassUp<CompoundRead<T>>();
            if (chainsValue!.Count > 0)
                return Failure.From(DataGatewayLogger<CompoundDataSetType>.CompoundUnionChainNotRun(ctx.Logger.ForOwner<CompoundDataSetType>(), ctx.Config.Name, source.SourceName));
        }

        var fields = ctx.Config.Fields.Where(f => f.IsCurrent && !f.IsDeleted && !f.IsCalculated).OrderBy(f => f.Ordinal).Select(f => f.Name).ToList();
        var branches = new List<IUnionBranch>(sources.Count - 1);
        foreach (var source in sources.Where(source => !ReferenceEquals(source, primarySource)))
        {
            if (DataSetExecutionHelpers.GetContainerName(source) is not { } container)
                return Failure.From(DataGatewayLogger<CompoundDataSetType>.SourceNoContainer(ctx.Logger.ForOwner<CompoundDataSetType>(), source.SourceName, ctx.Config.Name));
            branches.Add(new UnionBranch { ContainerName = container, PathName = DataSetExecutionHelpers.GetPathName(source), Fields = UnionColumns(source, fields) });
        }

        var ordering = DataSetKeyOrder.For(ctx.Config, command, ctx.Logger);
        if (!ordering.HasSucceeded(out var orderingValue))
            return ordering.PassUp<CompoundRead<T>>();

        var readFilter = DataSetReadFilter.For(ctx, command);
        if (!readFilter.HasSucceeded(out var readFilterValue))
            return readFilter.PassUp<CompoundRead<T>>();

        var named = fields.ToDictionary(name => name, name => name, StringComparer.OrdinalIgnoreCase);
        var unowned = UnownedField(readFilterValue?.Root, named);
        if (unowned is null && orderingValue is { } stated)
            unowned = stated.OrderedFields.Select(field => field.PropertyName).FirstOrDefault(name => !named.ContainsKey(name));
        if (unowned is not null)
            return Failure.From(DataGatewayLogger<CompoundDataSetType>.CompoundFieldNotOwned(ctx.Logger.ForOwner<CompoundDataSetType>(), ctx.Config.Name, unowned));

        var unionQuery = new QueryCommand<T>
        {
            Projection = new ProjectionExpression { Fields = UnionColumns(primarySource, fields) },
            Unions = branches,
            Filter = readFilterValue,
            Ordering = orderingValue,
            Paging = (command as IQueryCommand)?.Paging,
        };
        return Result<CompoundRead<T>>.Succeeded(new CompoundRead<T>(unionQuery, primarySource, primaryContainerName));
    }

    // A source's columns for a union branch: the column it maps each field to, under the field's own name, in field order.
    private static List<ProjectionField> UnionColumns(DataSetSourceConfiguration source, List<string> fields) =>
        [.. fields.Select(field => new ProjectionField { PropertyName = source.FieldMappings[field], Alias = field })];

    // The container and physical column of the source that holds a field, as the joined query names it.
    private sealed record FieldOwner(string Field, string SourceName, string Container, string Physical)
    {
        public string Qualified => string.Concat(Container, ".", Physical);
    }

    // Which source holds each of the data set's stored fields: the one source whose field mappings name it, which CompoundMappingRules has
    // already checked (FDW-5022). Calculated fields have no column; they are applied after the read.
    private static (List<FieldOwner> Owners, Result Refusal) FieldOwners(
        DataSetExecutionContext ctx,
        IList<DataSetSourceConfiguration> sources)
    {
        var owners = new List<FieldOwner>();
        foreach (var field in ctx.Config.Fields.Where(f => f.IsCurrent && !f.IsDeleted && !f.IsCalculated))
        {
            var owningSource = sources.First(source => source.FieldMappings.ContainsKey(field.Name));
            var physicalColumn = owningSource.FieldMappings[field.Name];
            var sourceContainerName = DataSetExecutionHelpers.GetContainerName(owningSource);
            if (sourceContainerName == null)
                return ([], Failure.From(DataGatewayLogger<CompoundDataSetType>.SourceNoContainer(ctx.Logger.ForOwner<CompoundDataSetType>(), owningSource.SourceName, ctx.Config.Name)));

            owners.Add(new FieldOwner(field.Name, owningSource.SourceName, sourceContainerName, physicalColumn));
        }

        return (owners, Result.Succeeded());
    }

    // Every stored field, each qualified with its source's container and aliased to the data set's name for it.
    private static ProjectionExpression? Projection(List<FieldOwner> owners) =>
        owners.Count == 0
            ? null
            : new ProjectionExpression
            {
                Fields = [.. owners.Select(owner => new ProjectionField { PropertyName = owner.Physical, Alias = owner.Field, SourceContainer = owner.Container })],
            };

    private static (Result Refusal, List<IJoinExpression>? Joins) BuildJoinExpressions(
        DataSetExecutionContext ctx,
        IList<DataSetJoinConfiguration> joins,
        IList<DataSetSourceConfiguration> sources,
        string primaryContainerName)
    {
        var sourceLookup = sources.ToDictionary(s => s.SourceName, StringComparer.OrdinalIgnoreCase);
        var joinExpressions = new List<IJoinExpression>(joins.Count);

        foreach (var join in joins.OrderBy(j => j.Ordinal))
        {
            if (!sourceLookup.TryGetValue(join.LeftSourceName, out var leftSource))
                return (Failure.From(DataGatewayLogger<CompoundDataSetType>.JoinSourceNotFound(ctx.Logger.ForOwner<CompoundDataSetType>(), ctx.Config.Name, join.LeftSourceName)), null);

            if (!sourceLookup.TryGetValue(join.RightSourceName, out var rightSource))
                return (Failure.From(DataGatewayLogger<CompoundDataSetType>.JoinSourceNotFound(ctx.Logger.ForOwner<CompoundDataSetType>(), ctx.Config.Name, join.RightSourceName)), null);

            var leftContainerName = DataSetExecutionHelpers.GetContainerName(leftSource);
            if (leftContainerName == null)
                return (Failure.From(DataGatewayLogger<CompoundDataSetType>.SourceNoContainer(ctx.Logger.ForOwner<CompoundDataSetType>(), leftSource.SourceName, ctx.Config.Name)), null);

            var rightContainerName = DataSetExecutionHelpers.GetContainerName(rightSource);
            if (rightContainerName == null)
                return (Failure.From(DataGatewayLogger<CompoundDataSetType>.SourceNoContainer(ctx.Logger.ForOwner<CompoundDataSetType>(), rightSource.SourceName, ctx.Config.Name)), null);

            joinExpressions.Add(new JoinExpression
            {
                TargetContainerName = rightContainerName,
                // The path the right source is read in (FDW-8945): a container of that name in another path of the store is not the one joined.
                TargetPathName = DataSetExecutionHelpers.GetPathName(rightSource),
                // A join whose left side is not the primary source continues from the container an earlier join brought in (FDW-4991).
                SourceContainerName = string.Equals(leftContainerName, primaryContainerName, StringComparison.Ordinal) ? null : leftContainerName,
                // The join type's own option, by its name; the translator states it by the option's SQL keyword, never by the stored text
                // (FDW-5099).
                JoinType = StatedJoinType.Of(join.JoinType).Name,
                // Both columns of a pair are mapped: CompoundMappingRules refused a join column its source does not map (FDW-5022). A type with no
                // condition (Cross) states no pair, which JoinedDataSetRules checked (FDW-6808).
                JoinConditions = [.. join.OrderedColumns().Select(pair => (leftSource.FieldMappings[pair.LeftFieldName], rightSource.FieldMappings[pair.RightFieldName]))],
            });
        }

        return (Result.Succeeded(), joinExpressions);
    }

    /// <summary>The first key field of a page that an outer join may leave without a value, or null when every key field always has one (FDW-5024).</summary>
    /// <remarks>
    /// A page is cut by its key, and a keyset page asks for the rows after the last key, so a key that can be NULL repeats or skips rows.
    /// A source is optional when a join keeps every row of its other side: the right source of a join that keeps every left row, and every
    /// source joined before a join that keeps every right row. Which side a join keeps is its join type's own statement.
    /// </remarks>
    private static string? KeyOnOptionalSide(
        DataSetExecutionContext ctx, IDataCommand command, List<FieldOwner> owners, IList<DataSetJoinConfiguration> joins, string primarySourceName)
    {
        if ((command as IQueryCommand)?.Paging is null)
            return null;

        var joined = new List<string> { primarySourceName };
        var optional = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var join in joins.OrderBy(j => j.Ordinal))
        {
            var kind = StatedJoinType.Of(join.JoinType);
            if (kind.IncludesAllRight)
                optional.UnionWith(joined);
            if (kind.IncludesAllLeft)
                optional.Add(join.RightSourceName);
            joined.Add(join.RightSourceName);
        }

        return ctx.Config.Fields
            .Where(field => field.IsCurrent && !field.IsDeleted && field.IsKey && !field.IsCalculated)
            .Select(field => field.Name)
            .FirstOrDefault(key => owners.Any(owner =>
                string.Equals(owner.Field, key, StringComparison.OrdinalIgnoreCase) && optional.Contains(owner.SourceName)));
    }

    /// <summary>The read's filter and order in the joined query's names: each field qualified with the container of the source that holds it.</summary>
    /// <remarks>
    /// The order is <see cref="DataSetKeyOrder.For"/>: the caller's with the key fields as a tie-break, else the key fields when the read
    /// is a page. A field none of the sources holds is refused, never sent to the primary table (FDW-4991).
    /// </remarks>
    private static (IFilterExpression? Filter, IOrderingExpression? Ordering, Result Refusal) ReadExpressions(
        DataSetExecutionContext ctx, IDataCommand command, List<FieldOwner> owners)
    {
        var ordering = DataSetKeyOrder.For(ctx.Config, command, ctx.Logger);
        if (!ordering.HasSucceeded(out var orderingValue))
            return (null, null, ordering.PassUp());

        var qualified = owners
            .GroupBy(owner => owner.Field, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Qualified, StringComparer.OrdinalIgnoreCase);
        // The data set's own filter ANDed with the caller's (FDW-4997), qualified like any filter of the joined query.
        var readFilter = DataSetReadFilter.For(ctx, command);
        if (!readFilter.HasSucceeded(out var readFilterValue))
            return (null, null, readFilter.PassUp());

        var filter = readFilterValue;

        var unowned = UnownedField(filter?.Root, qualified);
        if (unowned is null && orderingValue is { } stated)
            unowned = stated.OrderedFields.Select(field => field.PropertyName).FirstOrDefault(name => !qualified.ContainsKey(name));
        if (unowned is not null)
            return (null, null, Failure.From(DataGatewayLogger<CompoundDataSetType>.CompoundFieldNotOwned(ctx.Logger.ForOwner<CompoundDataSetType>(), ctx.Config.Name, unowned)));

        if (filter is null)
            return (null, PredicatePushdownAnalyzer.TranslateOrderingToPhysical(orderingValue, qualified), Result.Succeeded());

        var translated = ctx.Pushdown.TranslateToPhysical(filter, qualified);
        // A cancel is not a failure: it passes up whole (FDW-6064).
        return translated.IsFailure
            ? (null, null, translated.Caused(DataGatewayLogger<CompoundDataSetType>.FilterTranslationFailed(ctx.Logger.ForOwner<CompoundDataSetType>(), ctx.Config.Name, translated.FailureReason().Message)).PassUp())
            : translated.HasSucceeded(out var translatedValue)
                ? (translatedValue, PredicatePushdownAnalyzer.TranslateOrderingToPhysical(orderingValue, qualified), Result.Succeeded())
                : (null, null, translated.PassUp());
    }

    // The first field a filter names that no source holds, or null when every one is held.
    private static string? UnownedField(IFilterNode? node, Dictionary<string, string> qualified) =>
        node is null ? null : FilterNodeKinds.Conditions(node).Select(condition => condition.PropertyName).FirstOrDefault(name => !qualified.ContainsKey(name));

    // Runs the pushed-down compound query through the single connection.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<T>> ExecuteCompoundQuery<T>(DataSetExecutionContext ctx, CompoundRead<T> read, CancellationToken ct)
    {
        var reached = await Reach(ctx, read.Query, read.Primary, read.PrimaryContainer, ct).ConfigureAwait(false);
        if (!reached.HasSucceeded(out var place))
            return reached.PassUp<T>();

        var (container, connection) = place;
        var result = await connection.Execute<T>(read.Query, container, ct).ConfigureAwait(false);

        return await ShapeRows(ctx, result, ct).ConfigureAwait(false);
    }

    // The primary source's container, with every container the query joins or stacks, and the connection its store is reached by; the whole read is admitted first.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<(IDataContainer Container, IDataConnection Connection)>> Reach(
        DataSetExecutionContext ctx, IQueryCommand query, DataSetSourceConfiguration primarySource, string primaryContainerName, CancellationToken ct)
    {
        // The joined containers are resolved with the primary: the translator finds a join target among the containers resolved with it
        // (FDW-4328), as the gateway resolves them for any command that joins.
        var joined = ContainersJoined.By(query, primaryContainerName);
        var containerResult = await (joined.Count == 0
                ? ctx.DataStoreProvider.Get(primarySource.DataStoreName, primarySource.PathValue, primaryContainerName, ct)
                : ctx.DataStoreProvider.Get(primarySource.DataStoreName, primarySource.PathValue, primaryContainerName, joined, ct))
            .ConfigureAwait(false);
        if (!containerResult.HasSucceeded(out var container))
            return containerResult.Caused(DataGatewayLogger<CompoundDataSetType>.SourceContainerBuildFailed(ctx.Logger.ForOwner<CompoundDataSetType>(), primarySource.SourceName)).WithoutValue().PassUp<(IDataContainer, IDataConnection)>();

        if (container == null)
            return Failure.From(DataGatewayLogger<CompoundDataSetType>.SourceContainerBuildFailed(ctx.Logger.ForOwner<CompoundDataSetType>(), primarySource.SourceName));

        if (container.Parent?.Store?.ConnectionId is not { } connectionId || connectionId == Guid.Empty)
            return Failure.From(DataGatewayLogger<CompoundDataSetType>.ConnectionRetrievalFailed(ctx.Logger.ForOwner<CompoundDataSetType>(), primarySource.DataStoreName,
                    "the container's DataStore carries no ConnectionId"));

        // The whole query is judged, so each joined or stacked source is judged with the first (FDW-11100).
        var admission = ContainerReads.Admission(query, container, ctx.Reader, ctx.Logger.ForOwner<CompoundDataSetType>());
        if (!admission.IsSuccess)
            return admission.PassUp<(IDataContainer, IDataConnection)>();

        var connectionResult = await ctx.ConnectionProvider.Get(connectionId, ct).ConfigureAwait(false);
        if (!connectionResult.HasSucceeded(out var connection) || connection == null)
            return ConnectionFailures.Caused<(IDataContainer, IDataConnection)>(
                connectionResult.WithoutValue(), DataGatewayLogger<CompoundDataSetType>.ConnectionRetrievalFailed(ctx.Logger.ForOwner<CompoundDataSetType>(), primarySource.DataStoreName, connectionResult.NoValueReason().Message));

        return Result<(IDataContainer, IDataConnection)>.Succeeded((container, connection));
    }

    /// <summary>
    /// Shapes the joined rows. The projection aliases every column to its logical name, so each
    /// source's attached transformation chains apply to the rows directly (FDW-877), then calculated
    /// fields read the transformed values.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(result))]
    private static async Task<Result<T>> ShapeRows<T>(
        DataSetExecutionContext ctx, Result<T> result, CancellationToken ct)
    {
        if (!result.HasSucceeded(out var rows) || rows == null)
            return result;

        var chains = await DataSetExecutionHelpers.ResolveChains(ctx, ctx.Config.Sources, ct).ConfigureAwait(false);
        if (!chains.HasSucceeded(out var chainsValue))
            return chains.PassUp<T>();
        if (chainsValue!.Count > 0)
            result = await DataSetExecutionHelpers.ApplyFieldTransformations(ctx, result, chainsValue, ctx.Config.Name, ct).ConfigureAwait(false);

        var calculatedFields = ctx.Config.Fields.Where(f => f.IsCalculated).ToList();
        if (calculatedFields.Count > 0 && result.HasSucceeded(out var transformedRows) && transformedRows != null)
        {
            DataGatewayLogger<CompoundDataSetType>.ApplyingCalculatedFields(ctx.Logger.ForOwner<CompoundDataSetType>(), calculatedFields.Count, ctx.Config.Name);
            result = DataSetExecutionHelpers.ApplyCalculatedFields(ctx, result, calculatedFields, ctx.Config.Name);
        }

        return result;
    }
}
