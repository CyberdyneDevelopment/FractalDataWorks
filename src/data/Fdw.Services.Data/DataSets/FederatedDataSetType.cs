using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Conventions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Data.RowSources.Abstractions;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Fdw.Services.Data.Transformations;
using Fdw.Web.RestEndpoints.Query;
using IDataField = Fdw.Data.DataSets.Abstractions.IDataField;
using System.Collections.Immutable;
using Fdw.ServiceTypes;
using Fdw.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Federated dataset strategy: sources spanning different stores / store types are each pulled
/// independently as <see cref="DataRecord"/> cursors and joined IN MEMORY (hash join), governed by the
/// dataset's federation strategy.
/// </summary>
/// <remarks>
/// Why: registered as the <c>"Federated"</c> member of <see cref="DataSetTypes"/>; selected when a
/// dataset's authored <c>Implementation</c> is <c>"Federated"</c>. A cross-store join cannot be
/// pushed down to any single backend, so it is performed in the application. The type option is a
/// stateless module-init singleton; per-execution state flows through the
/// <see cref="DataSetExecutionContext"/>.
/// <para>
/// Each source is pulled as <c>IRecordSource&lt;DataRecord&gt;</c> through the
/// <see cref="IRecordSourceConnection"/> capability — the join keys and merges over typed
/// <see cref="DataRecord"/> cells (<c>record["field"]</c>), never <c>dynamic</c>, an
/// or a dictionary round-trip. A source whose connection does not advertise the
/// record-source capability FAILS LOUD (NO FALLBACKS) rather than degrading to a materializing path.
/// </para>
/// </remarks>
[TypeOption(typeof(DataSetTypes), "Federated")]
public sealed class FederatedDataSetType : DataSetTypeBase
{
    // The federation strategy a Federated or Graph data set that states none reads under (FDW-6806, FDW-6901): declared here, on the kind a
    // data set selects; a host changes it with ServiceTypeDefaults.Override before it registers, and its configuration wins over both.
    private readonly IReadOnlyDictionary<string, object> _defaults;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> DeclaredDefaults => _defaults;

    /// <summary>Initializes a new instance of the <see cref="FederatedDataSetType"/> class.</summary>
    public FederatedDataSetType()
        : base("Federated", "Multi-store dataset joined in memory per the federation strategy",
            typeof(object), Array.Empty<IDataField>(), category: "DataSetStrategy")
    {
        _defaults = ServiceTypeDefaults.With(base.DeclaredDefaults, (DataSetDeclaredDefaults.FederationDefaultStrategy, "Optimized"));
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<T>> Execute<T>(
        IDataSetExecutionContext context, IDataCommand command, CancellationToken ct = default)
    {
        if (context is not DataSetExecutionContext ctx)
            return Failure.From(DataServiceResultCodes.ByName("DataSetConfigurationRequired"), context.Logger);

        var logger = ctx.Logger.ForOwner<FederatedDataSetType>();
        if (command is IQueryCommand { Aggregation: not null })
            return Failure.From(DataServiceResultCodes.ByName("DataSetNotGroupable"), ctx.Logger, ResultDetails.Create("dataSet", ctx.Config.Name, "reason", "a Federated data set builds its rows from more than one read, so it has no one query to group"));

        if (ctx.Config is not IFederatedDataSetConfiguration federated)
            return DataSetExecutionHelpers.KindMismatch<T>(ctx, "Federated");

        IReadOnlyList<DataSetSourceConfiguration> sources =
            ctx.Config.Sources is IReadOnlyList<DataSetSourceConfiguration> list ? list : [.. ctx.Config.Sources ?? []];
        if (sources.Count == 0)
            return Failure.From(DataGatewayLogger<FederatedDataSetType>.DataSetNoSources(logger, ctx.Config.Name));

        // A join to a source the data set does not have, or by a type that is missing, unknown or joins nothing, is refused before any source
        // is read, never run as an inner join (FDW-5022, FDW-5049, FDW-5087, FDW-5099).
        var joinSources = JoinedDataSetRules.Validate(federated, ctx.Logger);
        if (!joinSources.IsSuccess)
            return joinSources.PassUp<T>();

        // The strategy and its options (FDW-6806, FDW-6901): the data set's own, else the FDW-level settings, else what the strategy declares.
        var options = FederationResolution.Resolve(ctx.Federation, ctx.Config.Name, federated.FederationStrategy, [.. federated.FederationOptions], logger);
        if (!options.HasSucceeded(out var optionsValue))
            return options.PassUp<T>();

        DataGatewayLogger<FederatedDataSetType>.ExecutingMultiSourceDataSet(logger, ctx.Config.Name, sources.Count);
        return await ExecuteDistributed<T>(ctx, command, sources, federated, optionsValue!, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<T>> ExecuteDistributed<T>(
        DataSetExecutionContext ctx,
        IDataCommand command,
        IReadOnlyList<DataSetSourceConfiguration> sources,
        IFederatedDataSetConfiguration federated,
        ResolvedFederation options,
        CancellationToken ct)
    {
        DataGatewayLogger<FederatedDataSetType>.ExecutingDistributedDataSetInternal(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, sources.Count);

        try
        {
            // Ordering and paging are NOT applied here: the join is in memory, so they would have to
            // follow it, and PagesInStore stays false until they do (FDW-876, FDW-884).
            // The data set's own filter ANDed with the caller's (FDW-4997), decomposed to each source like any filter.
            var readFilter = DataSetReadFilter.For(ctx, command);
            if (!readFilter.HasSucceeded(out var readFilterValue))
                return readFilter.PassUp<T>();

            var inputFilter = readFilterValue;
            var fieldMappings = PreResolveFieldMappings(sources);

            // A condition on a field the joined rows do not carry would match nothing or be ignored; it is refused (FDW-5049).
            if (UncarriedField(ctx.Config, inputFilter?.Root, fieldMappings) is { } uncarried)
                return Failure.From(DataGatewayLogger<FederatedDataSetType>.FederatedFieldNotCarried(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, uncarried));

            var decomposed = ctx.Pushdown.DecomposeBySource(inputFilter, ctx.Config, sources, fieldMappings);
            if (!decomposed.HasSucceeded(out var decomposedValue))
                return decomposed.Caused(DataGatewayLogger<FederatedDataSetType>.FilterDecompositionFailed(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, (decomposed.IsFailure ? decomposed.FailureReason().Message : decomposed.CurrentMessage ?? string.Empty))).WithoutValue().PassUp<T>();

            IReadOnlyDictionary<string, IFilterExpression> sourceFilters = decomposedValue is { } decomposedFilters
                ? decomposedFilters
                : ImmutableDictionary<string, IFilterExpression>.Empty.WithComparers(StringComparer.OrdinalIgnoreCase);
            DataGatewayLogger<FederatedDataSetType>.FilterDecomposed(ctx.Logger.ForOwner<FederatedDataSetType>(), sourceFilters.Count);

            var pulled = await PullAllSources(ctx, sources, sourceFilters, fieldMappings, options, ct).ConfigureAwait(false);
            if (!pulled.HasSucceeded(out var pulledValue) || pulledValue is null)
                return pulled.PassUp<T>();

            return await CombineAndShape<T>(ctx, pulledValue, sources, federated, inputFilter, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return Failure.From(DataGatewayLogger<FederatedDataSetType>.FederatedExecutionException(ctx.Logger.ForOwner<FederatedDataSetType>(), ex, ctx.Config.Name));
        }
    }

    // What the pulled sources become, split out of ExecuteDistributed to keep it under FDW007's complexity limit (build list r300): a union
    // stacks their rows; otherwise they are joined, the whole read filter cuts the joined rows, and each source's attached chains run on them.
    // ExecuteDistributed calls it inside its try, so an exception here is reported as before.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<T>> CombineAndShape<T>(
        DataSetExecutionContext ctx,
        Dictionary<string, MaterializedSource> pulled,
        IReadOnlyList<DataSetSourceConfiguration> sources,
        IFederatedDataSetConfiguration federated,
        IFilterExpression? inputFilter,
        CancellationToken ct)
    {
        // A union stacks the sources' rows; a join joins them; one source is its own rows. JoinedDataSetRules refused, before any pull, a
        // data set of several sources that states neither, and a statement its joins contradict (FDW-6946).
        if (SourceCombinationRules.IsUnion(federated))
            return await ReadUnion<T>(ctx, pulled, sources, inputFilter, ct).ConfigureAwait(false);

        var joined = await JoinRecords(ctx, pulled, sources, federated.Joins, ct).ConfigureAwait(false);
        if (!joined.HasSucceeded(out var joinedValue) || joinedValue is null)
            return joined.PassUp<T>();

        // Each source's attached chains run on the joined logical records (FDW-877), after the whole read filter has cut them.
        var chains = await DataSetExecutionHelpers.ResolveChains(ctx, sources, ct).ConfigureAwait(false);
        if (!chains.HasSucceeded(out var chainsValue))
            return chains.PassUp<T>();
        var transformed = await KeptAndTransformed(ctx, joinedValue, inputFilter, chainsValue!, ct).ConfigureAwait(false);
        if (!transformed.HasSucceeded(out var transformedValue))
            return transformed.PassUp<T>();

        DataGatewayLogger<FederatedDataSetType>.FederatedExecutionCompleted(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, transformedValue!.Count, 0, 0, 0);
        return ConvertRecordsToType<T>(ctx, transformedValue!);
    }

    // The whole read filter applied to the joined logical rows (FDW-5049): a part no source applied in its store (its field is held by more
    // than one source, by a source that does not filter, or by one an outer join may leave empty) is applied here, never dropped. A part a
    // source did apply keeps the same rows, so applying it again changes nothing.
    // The kept rows then pass through the attached chains.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<List<DataRecord>>> KeptAndTransformed(
        DataSetExecutionContext ctx, List<DataRecord> rows, IFilterExpression? filter,
        IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>> chains, CancellationToken ct)
    {
        var kept = InMemoryQuery.Kept(rows, row => row.ToDictionary(), filter?.Root, ctx.Logger);
        return !kept.HasSucceeded(out var matching) || matching is null
            ? kept
            : await DataSetExecutionHelpers.ApplyFieldTransformations(ctx, matching, chains, ctx.Config.Name, ct).ConfigureAwait(false);
    }

    // The first field a filter names that the joined rows do not carry: neither a stored field of the data set nor a logical name one of
    // its sources maps; null when every one is carried.
    private static string? UncarriedField(
        IDataSetImplementationConfiguration dataSet, IFilterNode? node, Dictionary<string, IReadOnlyDictionary<string, string>> fieldMappings)
    {
        if (node is null)
            return null;

        var carried = dataSet.Fields.Where(f => f.IsCurrent && !f.IsDeleted && !f.IsCalculated).Select(f => f.Name)
            .Concat(fieldMappings.Values.SelectMany(mappings => mappings.Keys))
            .ToHashSet(StringComparer.Ordinal);
        return FilterFieldNames(node).FirstOrDefault(name => !carried.Contains(name));
    }

    private static IEnumerable<string> FilterFieldNames(IFilterNode node) =>
        FilterNodeKinds.Conditions(node).Select(condition => condition.PropertyName);

    private static Dictionary<string, IReadOnlyDictionary<string, string>> PreResolveFieldMappings(
        IReadOnlyList<DataSetSourceConfiguration> sources)
    {
        var fieldMappingsBySource = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            if (source.FieldMappings.Count > 0)
                fieldMappingsBySource[source.SourceName] = source.FieldMappings;
        }
        return fieldMappingsBySource;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<Dictionary<string, MaterializedSource>>> PullAllSources(
        DataSetExecutionContext ctx,
        IReadOnlyList<DataSetSourceConfiguration> sources,
        IReadOnlyDictionary<string, IFilterExpression> sourceFilters,
        Dictionary<string, IReadOnlyDictionary<string, string>> fieldMappings,
        ResolvedFederation options,
        CancellationToken ct)
    {
        async Task<(string SourceName, Result<MaterializedSource> Result)> RunOne(DataSetSourceConfiguration s)
            => (s.SourceName, await PullSource(ctx, s, sourceFilters, fieldMappings, ct).ConfigureAwait(false));

        // In the Priority order each source states when the options say so (ties keep their declared order), else in declared order (FDW-6901).
        IReadOnlyList<DataSetSourceConfiguration> reads = options.OrdersSources ? [.. sources.OrderBy(s => s.Priority)] : sources;
        (string SourceName, Result<MaterializedSource> Result)[] results;

        if (options.ReadsInParallel)
        {
            using var limit = new SemaphoreSlim(options.MaxParallelReads);
            async Task<(string SourceName, Result<MaterializedSource> Result)> RunLimited(DataSetSourceConfiguration s)
            {
                await limit.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    return await RunOne(s).ConfigureAwait(false);
                }
                finally
                {
                    limit.Release();
                }
            }

            results = await Task.WhenAll(reads.Select(RunLimited)).ConfigureAwait(false);
        }
        else
        {
            var sequential = new List<(string, Result<MaterializedSource>)>(reads.Count);
            foreach (var s in reads)
                sequential.Add(await RunOne(s).ConfigureAwait(false));
            results = sequential.ToArray();
        }

        // A cancel is not a failure (FDW-6064): the first source read that was cancelled passes up whole, never folded into SourceQueryFailures
        // with the failures (FDW-7096's DataSetTypeSourceCancelTests, strict build r302).
        foreach (var r in results)
        {
            if (r.Result.IsCancelled)
                return r.Result.PassUp<Dictionary<string, MaterializedSource>>();
        }

        var map = new Dictionary<string, MaterializedSource>(StringComparer.OrdinalIgnoreCase);
        var failures = new List<Result>();
        var reasons = new List<string>();
        foreach (var r in results)
        {
            if (r.Result.HasSucceeded(out var source))
            {
                map[r.SourceName] = source;
                continue;
            }

            failures.Add(r.Result.PassUp());
            reasons.Add($"{r.SourceName}: {r.Result.CurrentMessage}");
        }

        // The code of a source's own failure comes first and the summary last (FDW-11100).
        if (failures.Count > 0)
        {
            Result failed = failures.Count == 1 ? failures[0] : Failure.Combine(failures);
            return failed.Caused(DataGatewayLogger<FederatedDataSetType>.SourceQueryFailures(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, string.Join("; ", reasons)))
                .PassUp<Dictionary<string, MaterializedSource>>();
        }

        DataGatewayLogger<FederatedDataSetType>.SourceQueriesCompleted(ctx.Logger.ForOwner<FederatedDataSetType>(), results.Length);
        return Result<Dictionary<string, MaterializedSource>>.Succeeded(map);
    }

    [ConventionOverride(MaxCyclomaticComplexity = 20)]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<MaterializedSource>> PullSource(
        DataSetExecutionContext ctx,
        DataSetSourceConfiguration sourceConfig,
        IReadOnlyDictionary<string, IFilterExpression> sourceFilters,
        Dictionary<string, IReadOnlyDictionary<string, string>> fieldMappings,
        CancellationToken ct)
    {
        var sourceName = sourceConfig.SourceName;
        fieldMappings.TryGetValue(sourceName, out var mappingsForSource);

        IFilterExpression? translatedFilter = null;
        if (sourceFilters.TryGetValue(sourceName, out var rawFilter) && rawFilter is not null)
        {
            var translation = ctx.Pushdown.TranslateToPhysical(rawFilter, mappingsForSource);
            if (!translation.HasSucceeded(out var translationValue))
                return translation.Caused(DataGatewayLogger<FederatedDataSetType>.FilterTranslationFailed(ctx.Logger.ForOwner<FederatedDataSetType>(), sourceName, (translation.IsFailure ? translation.FailureReason().Message : translation.CurrentMessage ?? string.Empty))).WithoutValue().PassUp<MaterializedSource>();
            translatedFilter = translationValue;
        }

        var containerName = GetContainerName(sourceConfig);
        if (string.IsNullOrEmpty(containerName))
            return Failure.From(DataGatewayLogger<FederatedDataSetType>.SourceContainerBuildFailed(ctx.Logger.ForOwner<FederatedDataSetType>(), sourceName));

        var containerResult = await ctx.DataStoreProvider
            .Get(sourceConfig.DataStoreName, sourceConfig.PathValue, containerName, ct)
            .ConfigureAwait(false);
        if (!containerResult.HasSucceeded(out var container))
            return containerResult.Caused(DataGatewayLogger<FederatedDataSetType>.SourceContainerBuildFailed(ctx.Logger.ForOwner<FederatedDataSetType>(), sourceName)).WithoutValue().PassUp<MaterializedSource>();

        if (container is null)
            return Failure.From(DataGatewayLogger<FederatedDataSetType>.SourceContainerBuildFailed(ctx.Logger.ForOwner<FederatedDataSetType>(), sourceName));

        if (container.Parent?.Store?.ConnectionId is not { } connectionId || connectionId == Guid.Empty)
            return Failure.From(DataGatewayLogger<FederatedDataSetType>.ConnectionRetrievalFailed(ctx.Logger.ForOwner<FederatedDataSetType>(), sourceConfig.DataStoreName,
                    "the container's DataStore carries no ConnectionId"));

        // A source is read without a projection, so it never returns a privileged column.
        var sourceQuery = new QueryCommand<DataRecord> { Filter = translatedFilter };
        var admission = ContainerReads.Admission(sourceQuery, container, ctx.Reader, ctx.Logger.ForOwner<FederatedDataSetType>());
        if (!admission.IsSuccess)
            return admission.PassUp<MaterializedSource>();

        var connectionResult = await ctx.ConnectionProvider.Get(connectionId, ct).ConfigureAwait(false);
        if (!connectionResult.HasSucceeded(out var connection) || connection is null)
            return ConnectionFailures.Caused<MaterializedSource>(
                connectionResult.WithoutValue(), DataGatewayLogger<FederatedDataSetType>.ConnectionRetrievalFailed(ctx.Logger.ForOwner<FederatedDataSetType>(), sourceConfig.DataStoreName, connectionResult.NoValueReason().Message));

        if (connection is not IRecordSourceConnection recordConnection)
            return Failure.From(DataGatewayLogger<FederatedDataSetType>.FederatedSourceNotRecordCapable(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, sourceName, sourceConfig.DataStoreName));

        DataGatewayLogger<FederatedDataSetType>.ExecutingSourceQuery(ctx.Logger.ForOwner<FederatedDataSetType>(), sourceName, containerName);
        var read = await ReadRecords(ctx, recordConnection, sourceQuery, container, sourceName, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || mappingsForSource is null)
            return read;

        // The records come back in the store's names; the join, the chains and the result use the data set's (FDW-3629).
        var logical = DataSetExecutionHelpers.RenameToLogical(ctx, readValue.Schema, readValue.Records, mappingsForSource, sourceName);
        return Result<MaterializedSource>.Succeeded(new MaterializedSource(logical.Records, logical.Schema));
    }

    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(50000, 119999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<MaterializedSource>> ReadRecords(
        DataSetExecutionContext ctx,
        IRecordSourceConnection connection,
        IDataCommand command,
        IDataContainer container,
        string sourceName,
        CancellationToken ct)
    {
        var logger = ctx.Logger.ForOwner<FederatedDataSetType>();
        var openResult = await connection.OpenRecordSource(command, container, ct).ConfigureAwait(false);
        if (!openResult.HasSucceeded(out var open) || open is null)
            return openResult.PassUp<MaterializedSource>();

        var recordSource = open;
        await using (recordSource.ConfigureAwait(false))
        {
            var records = new List<DataRecord>();
            await foreach (var recordResult in recordSource.Read(ct).ConfigureAwait(false))
            {
                // A stream that ends in a cancel passes it up whole, never as FederatedRecordReadFailed (FDW-6064, r302).
                if (recordResult.IsCancelled)
                    return recordResult.PassUp<MaterializedSource>();
                if (!recordResult.HasSucceeded(out var recordResultValue))
                    return recordResult.Caused(DataGatewayLogger<FederatedDataSetType>.FederatedRecordReadFailed(logger, ctx.Config.Name, sourceName, (recordResult.IsFailure ? recordResult.FailureReason().Message : recordResult.CurrentMessage ?? string.Empty))).WithoutValue().PassUp<MaterializedSource>();
                records.Add(recordResultValue);
            }

            DataGatewayLogger<FederatedDataSetType>.SourceQueryCompleted(logger, sourceName, records.Count);
            return Result<MaterializedSource>.Succeeded(new MaterializedSource(records, recordSource.Schema));
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<List<DataRecord>>> JoinRecords(
        DataSetExecutionContext ctx,
        Dictionary<string, MaterializedSource> sourceData,
        IReadOnlyList<DataSetSourceConfiguration> sources,
        IList<DataSetJoinConfiguration> joins,
        CancellationToken ct)
    {
        // No joins is a data set of one source, whose rows are the data set's: SourceCombinationRules refused several sources that state no join.
        if (joins.Count == 0)
            return Result<List<DataRecord>>.Succeeded([.. sources.SelectMany(source => sourceData[source.SourceName].Records)]);

        MaterializedSource? accumulated = null;
        var keyRule = new KeyRule(ctx);

        foreach (var join in joins.OrderBy(j => j.Ordinal))
        {
            if (!sourceData.TryGetValue(join.LeftSourceName, out var left))
                return Failure.From(DataGatewayLogger<FederatedDataSetType>.JoinSourceNotFound(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, join.LeftSourceName));
            if (!sourceData.TryGetValue(join.RightSourceName, out var right))
                return Failure.From(DataGatewayLogger<FederatedDataSetType>.JoinSourceNotFound(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, join.RightSourceName));

            // The first join starts from its left source's rows; every later one from the rows joined so far.
            var step = await JoinOne(ctx, join, accumulated is { } soFar ? soFar : left, right, keyRule, ct).ConfigureAwait(false);
            if (!step.HasSucceeded(out var stepValue))
                return step.PassUp<List<DataRecord>>();

            accumulated = stepValue;
            DataGatewayLogger<FederatedDataSetType>.JoinCompleted(
                ctx.Logger.ForOwner<FederatedDataSetType>(), join.LeftSourceName, join.RightSourceName, join.Columns.Count, join.JoinType, stepValue.Records.Count);
        }

        return Result<List<DataRecord>>.Succeeded(accumulated is { } joined ? joined.Records : []);
    }

    // One join: the rows on its left, with the rows of the source it brings in on its right. The join type's own statement decides the rows
    // (FDW-5087); JoinedDataSetRules refused, before any pull, a type that does not join and column pairs that do not fit it (FDW-6808).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<MaterializedSource>> JoinOne(
        DataSetExecutionContext ctx, DataSetJoinConfiguration join, MaterializedSource left, MaterializedSource right, KeyRule keyRule,
        CancellationToken ct)
    {
        var kind = StatedJoinType.Of(join.JoinType);
        if (!kind.RequiresConditions)
        {
            // No condition, both sides kept: every left row with every right row (Cross).
            var everyColumn = CombineSchema(left.Schema, right.Schema, ImmutableDictionary<int, int>.Empty);
            return Result<MaterializedSource>.Succeeded(new MaterializedSource(CrossJoin(left.Records, right.Records, everyColumn), everyColumn));
        }

        var pairs = join.OrderedColumns();
        if (MissingJoinField(ctx, join, pairs, left.Schema, right.Schema) is { } missing)
            return Failure.From(missing);

        var comparer = await keyRule.Comparer(ct).ConfigureAwait(false);
        if (!comparer.HasSucceeded(out var comparerValue))
            return comparer.PassUp<MaterializedSource>();

        var sides = JoinSides.Of(pairs, left.Schema, right.Schema);
        var schema = CombineSchema(left.Schema, right.Schema, sides.SharedKeys);
        return Result<MaterializedSource>.Succeeded(new MaterializedSource(HashJoin(left.Records, right.Records, schema, sides, kind, comparerValue!), schema));
    }

    // A join field missing from its side would read as null on every record and match nothing: refused, never an empty result (FDW-3629).
    // Every pair is checked (FDW-6810).
    [ReturnsResultCodes(31070)]
    private static IGenericMessage? MissingJoinField(
        DataSetExecutionContext ctx, DataSetJoinConfiguration join, IReadOnlyList<DataSetJoinColumnConfiguration> pairs, RecordSchema left, RecordSchema right)
    {
        foreach (var pair in pairs)
        {
            if (left.GetFieldOrdinal(pair.LeftFieldName) < 0)
                return DataGatewayLogger<FederatedDataSetType>.JoinFieldNotFound(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, join.LeftSourceName, pair.LeftFieldName);
            if (right.GetFieldOrdinal(pair.RightFieldName) < 0)
                return DataGatewayLogger<FederatedDataSetType>.JoinFieldNotFound(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, join.RightSourceName, pair.RightFieldName);
        }

        return null;
    }

    // A union read (FDW-6946): each source's rows cut by the whole read filter and run through that source's own chains (FDW-877), never another
    // source's, then stacked in the data set's field order.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<T>> ReadUnion<T>(
        DataSetExecutionContext ctx,
        Dictionary<string, MaterializedSource> pulled,
        IReadOnlyList<DataSetSourceConfiguration> sources,
        IFilterExpression? inputFilter,
        CancellationToken ct)
    {
        var transformed = new Dictionary<string, MaterializedSource>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            var chains = await ctx.FieldTransformations.ForSource(source, ct).ConfigureAwait(false);
            if (!chains.HasSucceeded(out var chainsValue))
                return chains.PassUp<T>();

            var read = pulled[source.SourceName];
            var applied = await KeptAndTransformed(ctx, read.Records, inputFilter, chainsValue!, ct).ConfigureAwait(false);
            if (!applied.HasSucceeded(out var appliedValue))
                return applied.PassUp<T>();
            transformed[source.SourceName] = new MaterializedSource(appliedValue!, read.Schema);
        }

        var stacked = UnionRecords(ctx, transformed, sources);
        if (!stacked.HasSucceeded(out var stackedValue))
            return stacked.PassUp<T>();

        DataGatewayLogger<FederatedDataSetType>.FederatedExecutionCompleted(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, stackedValue!.Count, 0, 0, 0);
        return ConvertRecordsToType<T>(ctx, stackedValue!);
    }

    // The rows of a union (FDW-6946): every source's rows, every one kept, each laid out in the data set's field order, never a source's. Every
    // source maps every field (SourceCombinationRules, at save and before the pull); a field a source's rows do not carry is refused here too,
    // never read as null, and a field two sources state different types for is refused, never converted. A source that states no type for a
    // field is not compared: nothing is assumed about it.
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(20036, 20037)]
    private static Result<List<DataRecord>> UnionRecords(
        DataSetExecutionContext ctx, Dictionary<string, MaterializedSource> sourceData, IReadOnlyList<DataSetSourceConfiguration> sources)
    {
        var fields = ctx.Config.Fields.Where(f => f.IsCurrent && !f.IsDeleted && !f.IsCalculated).OrderBy(f => f.Ordinal).Select(f => f.Name).ToList();
        var schema = new RecordSchema([.. fields.Select((name, ordinal) => new RecordField(name, ordinal))]);
        var typed = new Dictionary<string, (string Source, string Type)>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<DataRecord>();
        foreach (var source in sources)
        {
            var read = sourceData[source.SourceName];
            var ordinals = new int[fields.Count];
            for (var index = 0; index < fields.Count; index++)
            {
                ordinals[index] = read.Schema.GetFieldOrdinal(fields[index]);
                if (ordinals[index] < 0)
                    return Failure.From(DataSetsResultCodes.ByName("UnionFieldNotMapped"), ctx.Logger, ResultDetails.Create("name", ctx.Config.Name, "source", source.SourceName, "field", fields[index]));

                if (UnionTypeMismatch(ctx, typed, source.SourceName, fields[index], read.Schema.Fields[ordinals[index]]) is { IsSuccess: false } mismatch)
                    return mismatch.PassUp<List<DataRecord>>();
            }

            foreach (var record in read.Records)
            {
                var values = new object?[fields.Count];
                for (var index = 0; index < fields.Count; index++)
                    values[index] = record.Values[ordinals[index]];
                rows.Add(new DataRecord(schema, values));
            }
        }

        DataGatewayLogger<FederatedDataSetType>.UnionRowsStacked(ctx.Logger.ForOwner<FederatedDataSetType>(), ctx.Config.Name, sources.Count, rows.Count);
        return Result<List<DataRecord>>.Succeeded(rows);
    }

    // The refusal of a field whose type this source states differently from an earlier source, or a success; the first source to state a type is kept.
    [ReturnsResultCodes(20037)]
    private static Result UnionTypeMismatch(
        DataSetExecutionContext ctx,
        Dictionary<string, (string Source, string Type)> typed,
        string sourceName,
        string field,
        Fdw.Data.Abstractions.IDataField column)
    {
        if (column.ExplicitType is not { } type)
            return Result.Succeeded();
        if (!typed.TryGetValue(field, out var first))
        {
            typed[field] = (sourceName, type.Name);
            return Result.Succeeded();
        }

        return string.Equals(first.Type, type.Name, StringComparison.Ordinal)
            ? Result.Succeeded()
            : Failure.From(DataSetsResultCodes.ByName("UnionFieldTypeMismatch"), ctx.Logger, ResultDetails.Create("name", ctx.Config.Name, "field", field, "type", first.Type)
                    .With("firstSource", first.Source).With("otherType", type.Name).With("source", sourceName));
    }

    // Where a join reads its keys and lays out a combined row: the key columns on each side in the order of the join's pairs, the left's width
    // in the combined row, and each right column the left already holds, by its place on the right and the left key's place in the combined
    // row. A pair whose two columns carry one name shares it: the combined row keeps it once, from the left.
    private readonly record struct JoinSides(
        IReadOnlyList<string> LeftFields, IReadOnlyList<string> RightFields, int LeftWidth, IReadOnlyDictionary<int, int> SharedKeys)
    {
        public static JoinSides Of(IReadOnlyList<DataSetJoinColumnConfiguration> pairs, RecordSchema left, RecordSchema right)
        {
            var shared = new Dictionary<int, int>();
            foreach (var pair in pairs.Where(pair => string.Equals(pair.LeftFieldName, pair.RightFieldName, StringComparison.OrdinalIgnoreCase)))
                shared[right.GetFieldOrdinal(pair.RightFieldName)] = left.GetFieldOrdinal(pair.LeftFieldName);

            return new JoinSides([.. pairs.Select(pair => pair.LeftFieldName)], [.. pairs.Select(pair => pair.RightFieldName)], left.FieldCount, shared);
        }
    }

    // The rows of a join on a condition, as its type states which sides it keeps (FDW-5087): every pair of rows that matches on every column
    // pair (FDW-6810), then each left row that matched nothing when it keeps every left row, then each right row that matched nothing when it
    // keeps every right row.
    private static List<DataRecord> HashJoin(
        List<DataRecord> leftRecords, List<DataRecord> rightRecords, RecordSchema combinedSchema, JoinSides sides, IJoinType kind, KeyValuesComparer comparer)
    {
        var rightLookup = new Dictionary<object?[], List<int>>(comparer);
        for (var index = 0; index < rightRecords.Count; index++)
        {
            if (!CompositeJoinKey.TryRead(rightRecords[index], sides.RightFields, out var key))
                continue;
            if (!rightLookup.TryGetValue(key, out var bucket))
                rightLookup[key] = bucket = [];
            bucket.Add(index);
        }

        var matchedRight = new bool[rightRecords.Count];
        var results = new List<DataRecord>();
        foreach (var left in leftRecords)
        {
            if (CompositeJoinKey.TryRead(left, sides.LeftFields, out var key) && rightLookup.TryGetValue(key, out var matches))
            {
                foreach (var index in matches)
                {
                    results.Add(Merge(left, rightRecords[index], combinedSchema, sides.SharedKeys));
                    matchedRight[index] = true;
                }
            }
            else if (kind.IncludesAllLeft)
            {
                results.Add(MergeLeftOuter(left, combinedSchema));
            }
        }

        if (kind.IncludesAllRight)
        {
            for (var index = 0; index < rightRecords.Count; index++)
            {
                if (!matchedRight[index])
                    results.Add(MergeRightOuter(rightRecords[index], combinedSchema, sides));
            }
        }

        return results;
    }

    // Every left row paired with every right row: a join on no condition that keeps both sides (Cross, FDW-5087).
    private static List<DataRecord> CrossJoin(List<DataRecord> leftRecords, List<DataRecord> rightRecords, RecordSchema combinedSchema)
    {
        var results = new List<DataRecord>(leftRecords.Count * rightRecords.Count);
        foreach (var left in leftRecords)
        {
            foreach (var right in rightRecords)
                results.Add(Merge(left, right, combinedSchema, ImmutableDictionary<int, int>.Empty));
        }

        return results;
    }

    // A right row that matched no left row: the left's columns null, except each shared key, which the right row's own value fills.
    private static DataRecord MergeRightOuter(DataRecord right, RecordSchema combinedSchema, JoinSides sides)
    {
        var values = new object?[combinedSchema.FieldCount];
        var rightValues = right.Values;
        foreach (var (rightOrdinal, leftOrdinal) in sides.SharedKeys)
            values[leftOrdinal] = rightValues[rightOrdinal];

        var next = sides.LeftWidth;
        for (var i = 0; i < rightValues.Length; i++)
        {
            if (!sides.SharedKeys.ContainsKey(i))
                values[next++] = rightValues[i];
        }

        return new DataRecord(combinedSchema, values);
    }

    // The left values, then the right values without the shared keys, which the left already holds.
    private static DataRecord Merge(DataRecord left, DataRecord right, RecordSchema combinedSchema, IReadOnlyDictionary<int, int> sharedKeys)
    {
        var values = new object?[combinedSchema.FieldCount];
        var leftValues = left.Values;
        var rightValues = right.Values;
        for (var i = 0; i < leftValues.Length; i++)
            values[i] = leftValues[i];
        var next = leftValues.Length;
        for (var i = 0; i < rightValues.Length; i++)
        {
            if (!sharedKeys.ContainsKey(i))
                values[next++] = rightValues[i];
        }

        return new DataRecord(combinedSchema, values);
    }

    private static DataRecord MergeLeftOuter(DataRecord left, RecordSchema combinedSchema)
    {
        var values = new object?[combinedSchema.FieldCount];
        var leftValues = left.Values;
        for (var i = 0; i < leftValues.Length; i++)
            values[i] = leftValues[i];
        return new DataRecord(combinedSchema, values);
    }

    private static RecordSchema CombineSchema(RecordSchema left, RecordSchema right, IReadOnlyDictionary<int, int> sharedKeys)
        => new(left.Fields.Concat(right.Fields.Where((_, ordinal) => !sharedKeys.ContainsKey(ordinal))).ToList());

    private static string? GetContainerName(DataSetSourceConfiguration source)
    {
        if (!string.IsNullOrEmpty(source.ContainerName))
            return source.ContainerName;
        if (!string.IsNullOrEmpty(source.HttpEndpoint))
            return source.HttpEndpoint;
        if (!string.IsNullOrEmpty(source.FilePath))
            return source.FilePath;
        return null;
    }

    [ReturnsResultCodes(31008)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsResultCodeRange(60000, 69999)]
    private static Result<T> ConvertRecordsToType<T>(DataSetExecutionContext ctx, List<DataRecord> records)
    {
        var targetType = typeof(T);
        if (!targetType.IsGenericType)
            return Failure.From(DataGatewayLogger<FederatedDataSetType>.CalculatedResultConversionFailed(ctx.Logger.ForOwner<FederatedDataSetType>(), targetType.Name));

        var genericDef = targetType.GetGenericTypeDefinition();
        if (genericDef != typeof(IEnumerable<>) && genericDef != typeof(List<>) && genericDef != typeof(ICollection<>))
            return Failure.From(DataGatewayLogger<FederatedDataSetType>.CalculatedResultConversionFailed(ctx.Logger.ForOwner<FederatedDataSetType>(), targetType.Name));

        var itemType = targetType.GetGenericArguments()[0];

        if (itemType == typeof(DataRecord))
            return Result<T>.Succeeded((T)(object)records);

        if (itemType == typeof(object))
            return Result<T>.Succeeded((T)(object)records.Cast<object>().ToList());

        if (itemType == typeof(Dictionary<string, object?>) || itemType == typeof(IDictionary<string, object?>))
            return Result<T>.Succeeded((T)(object)records
                .Select(r => new Dictionary<string, object?>(r.ToDictionary(), StringComparer.OrdinalIgnoreCase))
                .ToList());

        return ConvertRecordsToPocos<T>(records, itemType, ctx.Logger);
    }

    [ReturnsResultCodes(31008)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsResultCodeRange(60000, 69999)]
    private static Result<T> ConvertRecordsToPocos<T>(List<DataRecord> records, Type itemType, ILogger logger)
    {
        var mapper = PocoMapperCollection.ByName(itemType.Name);
        if (mapper == PocoMapperCollection.NotFound)
            return Failure.From(DataServiceResultCodes.ByName("MapperNotFound"), logger,
                ResultDetails.Create("TypeName", itemType.Name));

        var list = mapper.CreateList();
        foreach (var record in records)
        {
            var itemResult = mapper.MapFromDictionary(
                new Dictionary<string, object?>(record.ToDictionary(), StringComparer.OrdinalIgnoreCase), logger);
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

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    // How one read's joins match their keys: text by case or without it, as the server configures (FDW-8053). Asked at the first join that has a
    // condition and kept for the rest, so every join of one read matches alike. A read built without the policy is refused: no case rule is
    // assumed.
    private sealed class KeyRule(DataSetExecutionContext ctx)
    {
        private Result<KeyValuesComparer>? _comparer;

        [ReturnsResultCodeRange(20000, 139999)]
        [ReturnsResultCodeRange(150000, 159999)]
        public async Task<Result<KeyValuesComparer>> Comparer(CancellationToken cancellationToken = default) =>
            _comparer ??= await Read(cancellationToken).ConfigureAwait(false);

        [ReturnsResultCodeRange(20000, 139999)]
        [ReturnsResultCodeRange(150000, 159999)]
        private async Task<Result<KeyValuesComparer>> Read(CancellationToken cancellationToken)
        {
            if (ctx.JoinPolicy is not { } policy)
                return Failure.From(DataGatewayLogger<KeyRule>.JoinPolicyMissing(ctx.Logger.ForOwner<KeyRule>(), ctx.Config.Name));

            var ignoresCase = await policy.IgnoresCase(cancellationToken).ConfigureAwait(false);
            return ignoresCase.HasSucceeded(out var ignoresCaseValue)
                ? Result<KeyValuesComparer>.Succeeded(new KeyValuesComparer(ignoresCaseValue))
                : ignoresCase.PassUp<KeyValuesComparer>();
        }
    }

    private readonly struct MaterializedSource
    {
        public MaterializedSource(List<DataRecord> records, RecordSchema schema)
        {
            Records = records;
            Schema = schema;
        }

        public List<DataRecord> Records { get; }

        public RecordSchema Schema { get; }
    }
}
