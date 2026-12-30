using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Results;
using Fdw.Services.EtlGateway;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Runs;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Decides whether a run may act with the roles it was started with, for the pipeline it was started on (FDW-1087, FDW-1161).
/// </summary>
/// <remarks>
/// <para>
/// A run acts as its tenant run: the pipeline's tenant plus the roles whoever started it named. The roles belong to the run, not
/// to the pipeline, so a manual trigger names them in its body and a schedule records the ones its creator chose; whoever names
/// them may name only roles they hold themselves in the tenant they act in, so starting a run never grants more than its starter
/// holds.
/// </para>
/// <para>
/// Nothing at run time re-checks a permission per resource: the run's roles and the tenant's row-level security are all that
/// stand between a pipeline and the data it touches. So the roles are judged here, once, for everything the pipeline reaches.
/// Every data set it reads or writes must be visible to the caller and the roles must carry the matching datasets permission,
/// and what the data set's kind says a run reads or writes through it is judged in turn. Wherever the start reaches a data store (a data set's
/// source, what a Graph data set reads, a container the pipeline names), the store and the connection that serves it must be visible and carry the
/// matching datastores and connections permissions (FDW-8247, FDW-8269). A store the host declares is refused as a source and a destination; a
/// maintenance step may work there, with the same permissions (FDW-10373), in a run that acts for the global tenant (FDW-10466).
/// </para>
/// <para>
/// A data set is judged on what its read uses (FDW-8269): its kind states it (<c>IDataSetType.Reads</c> and <c>Writes</c>), and the start asks the
/// kind, never which kind it holds. A source's connection name is used by no read, so it is not judged (FDW-8247). The data sets a data set reads
/// through each other are checked first under the read's own nesting rule (<see cref="IDataSetNestingCheck"/>). A data set no run reads or writes is
/// refused with <c>PipelineRunDataSetNotRunnable</c>, and a source that states no data store with <c>PipelineRunSourceNamesNoDataStore</c>.
/// </para>
/// <para>
/// The roles reach a data store at the store's scope. A path or a container a workspace owns is the owner's, so once the roles reach everything,
/// each container the run writes is also judged at its owner's scope, as the identity the run will act with, and the admission is recorded where
/// the owner's decision asks for it (FDW-8482, <see cref="IDataStoreRunWrites"/>). A refusal there is the decision's own result. Ownership is
/// judged at the start alone.
/// </para>
/// <para>
/// A container is not required to be recorded (FDW-7988): a pipeline may read and write a table it creates itself. The start judges the store, the path and
/// the roles' permission; a container the caller's recorded read does not find is judged by <see cref="IUnrecordedContainerJudgment"/>, which refuses it when
/// the setting <c>UnrecordedContainersInRuns</c> is Refused or the table is recorded where the caller cannot see it, and leaves one that is not recorded for
/// the run to look up when a step first needs it. The start never asks the store's live connection; it reads the connection's record only (FDW-8269).
/// </para>
/// </remarks>
public sealed class PipelineRunAuthority
{
    private const string DataSetRead = "datasets:read";
    private const string DataSetWrite = "datasets:write";
    private const string ConnectionRead = "connections:read";
    private const string ConnectionWrite = "connections:write";
    private const string DataStoreRead = "datastores:read";
    private const string DataStoreWrite = "datastores:write";

    private readonly IRoleGrants _grants;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IConnectionConfigurationProvider _connections;
    private readonly IDataStoreProvider _dataStores;
    private readonly IUnrecordedContainerJudgment _unrecorded;
    private readonly IDataSetNestingCheck _nesting;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly PipelineRunWriteAdmission _writes;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunAuthority"/> class.</summary>
    /// <param name="grants">Expands the roles a run acts with into their permissions.</param>
    /// <param name="dataSets">Resolves data sets as the caller.</param>
    /// <param name="connections">Resolves connections as the caller.</param>
    /// <param name="dataStores">Resolves data stores and their containers as the caller.</param>
    /// <param name="unrecorded">Judges a container the caller's recorded read did not find (FDW-7988): the setting, the path, and whether it is hidden.</param>
    /// <param name="nesting">Checks the data sets a data set reads through each other under the read's own nesting rule (FDW-8269).</param>
    /// <param name="runWrites">Judges the run's writes of owned paths and containers at their owners' scopes (FDW-8482).</param>
    /// <param name="tenants">Reads the run's tenant, for the identity of a run that acts as a person.</param>
    /// <param name="accessor">The ambient caller, which is the person's view while a run that acts as a person is judged (FDW-8747).</param>
    public PipelineRunAuthority(
        IRoleGrants grants,
        IDataSetConfigurationProvider dataSets,
        IConnectionConfigurationProvider connections,
        IDataStoreProvider dataStores,
        IUnrecordedContainerJudgment unrecorded,
        IDataSetNestingCheck nesting,
        IDataStoreRunWrites runWrites,
        ITenantProvider tenants,
        IAuthenticationContextAccessor accessor)
    {
        _grants = grants;
        _dataSets = dataSets;
        _connections = connections;
        _dataStores = dataStores;
        _unrecorded = unrecorded;
        _nesting = nesting;
        _accessor = accessor;
        _writes = new PipelineRunWriteAdmission(dataSets, dataStores, runWrites, tenants);
    }

    /// <summary>Decides whether <paramref name="caller"/> may start the pipeline's run with <paramref name="runRoles"/>.</summary>
    /// <param name="caller">The caller starting the run.</param>
    /// <param name="reach">What the pipeline reads and writes.</param>
    /// <param name="runRoles">The roles the caller named for the run.</param>
    /// <param name="logger">The endpoint's logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or a 400-class refusal naming the role or the resource and why.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Authorize(
        IAuthenticationContext caller,
        PipelineReach reach,
        IReadOnlyList<string>? runRoles,
        ILogger<PipelineRunAuthority> logger,
        CancellationToken cancellationToken = default)
    {
        var chosen = RunRoleSelection.Chosen(runRoles);
        if (RunRoleSelection.Refusal(caller, chosen) is { } reason)
            return Refuse(logger, reach, chosen, reason);

        // The refusal above refuses a caller that acts in no tenant.
        var actor = new PipelineRunActor(caller.ActiveTenantId!.Value, RunPerson.Of(caller));
        return await Judge(reach, chosen, actor, false, logger, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Decides whether <paramref name="caller"/> may start the pipeline's run with <paramref name="runRoles"/> when the run acts in
    /// <paramref name="runTenant"/>, a tenant that may be other than the one the caller acts in (FDW-8737).
    /// </summary>
    /// <remarks>
    /// Why: a person's manual start can record its run in the pipeline's tenant (the ManualTriggerRecordsTenantOf setting, FDW-8428). The start is judged
    /// where the run runs, as that person: the caller still holds the roles they name, as <see cref="Authorize"/> requires, and the writes are admitted for
    /// <paramref name="runTenant"/>. The run roles are expanded in whatever view the host opens, because roles are a tenant's: a host judging a tenant other
    /// than the caller's opens a view of that tenant around this call. A start in a tenant other than the caller's then reads what the pipeline reaches as the
    /// person in <paramref name="runTenant"/>, the view the run has (FDW-8754, as for <see cref="AuthorizeScheduled"/>); in the caller's own tenant the caller is
    /// that view.
    /// </remarks>
    /// <param name="caller">The person starting the run.</param>
    /// <param name="reach">What the pipeline reads and writes.</param>
    /// <param name="runRoles">The roles the caller named for the run.</param>
    /// <param name="runTenant">The tenant the run acts in.</param>
    /// <param name="logger">The endpoint's logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or a 400-class refusal naming the role or the resource and why.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AuthorizeIn(
        IAuthenticationContext caller,
        PipelineReach reach,
        IReadOnlyList<string>? runRoles,
        Guid runTenant,
        ILogger<PipelineRunAuthority> logger,
        CancellationToken cancellationToken = default)
    {
        var chosen = RunRoleSelection.Chosen(runRoles);
        return RunRoleSelection.Refusal(caller, chosen) is { } reason
            ? Refuse(logger, reach, chosen, reason)
            : await Judge(reach, chosen, new PipelineRunActor(runTenant, RunPerson.Of(caller)), caller.ActiveTenantId != runTenant, logger, cancellationToken)
                .ConfigureAwait(false);
    }

    /// <summary>
    /// Decides whether a run a schedule fires may act with the roles the schedule recorded, for the pipeline as it is stored now.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why the firing caller need not hold the roles: a schedule fires with no person behind it, from the scheduler's own
    /// service credential, which spans every tenant. Whether the schedule's creator held the roles was decided when the schedule
    /// was created or changed; what this decides is that the pipeline, as it stands now, is still reachable with them.
    /// </para>
    /// <para>
    /// A run that acts as a person (a schedule's run-as grant, FDW-6144; a pipeline a person's run starts, FDW-8530) is judged in that person's view in
    /// <paramref name="tenantId"/>, the view it runs in (FDW-8747): the person narrowed to the run roles is the ambient caller for every read of the judgment
    /// and the caller before it is restored after. A run that acts as no person is judged in the view the host opens.
    /// </para>
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="reach">What the pipeline reads and writes.</param>
    /// <param name="runRoles">The roles the schedule recorded.</param>
    /// <param name="tenantId">The schedule's tenant, which the run acts in.</param>
    /// <param name="personId">The person the schedule's run-as grant states; null for a run that acts as its tenant run.</param>
    /// <param name="logger">The endpoint's logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or a 400-class refusal naming the role or the resource and why.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AuthorizeScheduled<TOwner>(
        PipelineReach reach,
        IReadOnlyList<string>? runRoles,
        Guid tenantId,
        Guid? personId,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var chosen = RunRoleSelection.Chosen(runRoles);
        return chosen.Count == 0
            ? Refuse(logger, reach, chosen, "a run names at least one role to act with")
            : await Judge(reach, chosen, new PipelineRunActor(tenantId, personId), personId is not null, logger, cancellationToken)
                .ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Judge<TOwner>(
        PipelineReach reach, IReadOnlyList<string> chosen, PipelineRunActor actor, bool inRunPersonView, ILogger<TOwner> logger, CancellationToken ct)
    {
        // Why outside any run's held containers: a start check asks the connection nothing, also for a pipeline a step of a running pipeline starts (FDW-7988).
        using var outside = RunContainers.Outside();
        var granted = await _grants.Get(chosen, ct).ConfigureAwait(false);
        if (granted.IsCancelled)
        {
            return granted.WithoutValue();
        }

        if (!granted.HasSucceeded(out var grantedValue))
        {
            // The expansion's own reason is the refusal's; one that gives none is a fault, not a refusal.
            return granted.CurrentMessage is { Length: > 0 } reason
                ? granted.Chain(EtlResultCodes.ByName("PipelineRunRefused"), logger, RefusalDetails(reach, chosen, reason)).PassUp()
                : granted.Caused(PipelineRunAuthorityLog<TOwner>.RunRolesExpansionUnexplained(logger, reach.PipelineName, string.Join(", ", chosen))).PassUp();
        }

        if (grantedValue is null)
            return Failure.From(PipelineRunAuthorityLog<TOwner>.RunRolesExpansionEmpty(logger, reach.PipelineName, string.Join(", ", chosen)));

        // Why the caller's own view otherwise: a person's own start is judged as the caller, and a run that acts as no person in the view the host opens.
        return inRunPersonView
            ? await ReachAsRunPerson(reach, chosen, grantedValue, actor, logger, ct).ConfigureAwait(false)
            : await Reach(reach, chosen, grantedValue, actor, null, logger, ct).ConfigureAwait(false);
    }

    // A run that acts as a person is judged in that person's view (FDW-8747): its identity is made once, as the executor makes it, is the ambient caller
    // for the reads and the owner judgment, and the caller before it is restored whatever the answer.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReachAsRunPerson<TOwner>(
        PipelineReach reach, IReadOnlyList<string> chosen, IReadOnlyCollection<string> permissions, PipelineRunActor actor, ILogger<TOwner> logger, CancellationToken ct)
    {
        var runner = await _writes.Identity(reach, chosen, permissions, actor, logger, ct).ConfigureAwait(false);
        if (!runner.HasSucceeded(out var runnerValue) || runnerValue is null)
            return runner.PassUp();

        var previous = _accessor.Current;
        _accessor.Current = runnerValue;
        try
        {
            return await Reach(reach, chosen, permissions, actor, runnerValue, logger, ct).ConfigureAwait(false);
        }
        finally
        {
            _accessor.Current = previous;
        }
    }

    // What the run reaches, then the owners of what it writes; the run's identity when it is already made.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Reach<TOwner>(
        PipelineReach reach, IReadOnlyList<string> chosen, IReadOnlyCollection<string> permissions, PipelineRunActor actor, IAuthenticationContext? runner,
        ILogger<TOwner> logger, CancellationToken ct)
    {
        var dataSets = await ReachDataSets(reach, chosen, permissions, logger, ct).ConfigureAwait(false);
        if (!dataSets.IsSuccess)
            return dataSets;

        var containers = await ReachContainers(reach, chosen, permissions, logger, ct).ConfigureAwait(false);
        if (!containers.IsSuccess)
            return containers;

        var hostStores = await ReachHostStores(reach, chosen, permissions, actor, runner, logger, ct).ConfigureAwait(false);
        if (!hostStores.IsSuccess)
            return hostStores;

        return await _writes.Admit(reach, chosen, permissions, actor, runner, logger, ct).ConfigureAwait(false);
    }

    // Every data set the pipeline reads or writes -- what its components, stages and steps name -- each under the read's own nesting rule first
    // (FDW-8269), then what it uses. One set of judged data sets serves the whole start, so a data set two others read is judged once and a cycle the
    // check did not see is never walked twice.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReachDataSets(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, ILogger logger, CancellationToken ct)
    {
        var judged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var reached in reach.DataSets)
        {
            var nesting = await _nesting.Check(reached.Name, ct).ConfigureAwait(false);
            if (!nesting.IsSuccess)
                return nesting;

            var refused = await ReachDataSet(reach, roles, permissions, reached, judged, logger, ct).ConfigureAwait(false);
            if (!refused.IsSuccess)
                return refused;
        }

        return Result.Succeeded();
    }

    // The data set itself, then what its kind says a run reads or writes through it (FDW-8269): reading or writing the data set is reading or writing
    // what it uses.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReachDataSet(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, ReachedDataSet reached, ISet<string> judged,
        ILogger logger, CancellationToken ct)
    {
        if (!judged.Add(string.Concat(reached.Writes ? "write:" : "read:", reached.Name)))
            return Result.Succeeded();

        // The data set's record only (FDW-10803): the judgment reads its implementation and sources, never a member another domain fills, so it costs no
        // description read and needs no DescriptionLanguage. The level and the caller it reads for are unchanged.
        var dataSet = (await _dataSets.Get(reached.Name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false)).NoValueWhenMissing();
        if (!dataSet.HasSucceeded(out var dataSetValue))
            return dataSet.PassUp();

        // A lookup that broke was returned above: the data set is not there for this caller (FDW-5189).
        if (dataSetValue is null)
            return Refuse(logger, reach, roles, $"data set '{reached.Name}' is not visible to the caller");

        var needed = reached.Writes ? DataSetWrite : DataSetRead;
        if (!PermissionCoverage.Covers(permissions, needed))
            return Refuse(logger, reach, roles, $"the roles do not carry {needed}, which {Verb(reached.Writes)} data set '{reached.Name}' needs");

        var uses = Uses(reach, roles, dataSetValue, reached.Writes, logger);
        if (!uses.HasSucceeded(out var usesValue) || usesValue is not { } what)
            return uses.PassUp();

        return await ReachWhatItUses(reach, roles, permissions, reached, what, judged, logger, ct).ConfigureAwait(false);
    }

    // What the data set's kind says a run reads, or writes, through it (FDW-8269). The start asks the kind and never which kind it holds. A kind this host does
    // not hold cannot read the data set, as the gateway refuses it, so the start refuses it too.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<DataSetReach> Uses(
        PipelineReach reach, IReadOnlyList<string> roles, IDataSetImplementationConfiguration dataSet, bool writes, ILogger logger)
    {
        var kind = DataSetTypes.ByName(dataSet.Implementation);
        if (ReferenceEquals(kind, DataSetTypes.NotFound))
            return Refuse(logger, reach, roles, $"data set '{dataSet.Name}' is of the kind '{dataSet.Implementation}', which this host does not hold")
                .PassUp<DataSetReach>();

        return writes ? kind.Writes(dataSet, logger) : kind.Reads(dataSet, logger);
    }

    // What a run uses through one data set, as its kind states it (FDW-8269): each data store with its connection, each container through the same check as
    // a container the pipeline names, and each data set it reads, judged as a data set in turn. A data set a run does not use, and a source with no data
    // store, are refused by their own codes.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReachWhatItUses(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, ReachedDataSet reached, DataSetReach uses,
        ISet<string> judged, ILogger logger, CancellationToken ct)
    {
        if (!uses.RunUsesIt)
            return RefuseNotRun(logger, reach, roles, reached, uses.Reason);

        if (uses.SourcesWithoutStore.Count > 0)
            return RefuseSourceWithNoStore(logger, reach, roles, reached.Name, uses.SourcesWithoutStore[0]);

        var stores = await ReachStores(reach, roles, permissions, uses.DataStores, reached.Writes, logger, ct).ConfigureAwait(false);
        if (!stores.IsSuccess)
            return stores;

        foreach (var container in uses.Containers)
        {
            var refused = await ReachContainer(
                reach, roles, permissions, new ReachedContainer(container.DataStore, container.Path, container.Container, reached.Writes), logger, ct).ConfigureAwait(false);
            if (!refused.IsSuccess)
                return refused;
        }

        foreach (var nested in uses.DataSets)
        {
            var refused = await ReachDataSet(reach, roles, permissions, new ReachedDataSet(nested, false), judged, logger, ct).ConfigureAwait(false);
            if (!refused.IsSuccess)
                return refused;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    // The data stores a data set uses without a container (a source's store, a component that selects from a store), each with its own connection.
    private async Task<Result> ReachStores(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, IReadOnlyList<string> stores, bool writes, ILogger logger, CancellationToken ct)
    {
        foreach (var name in stores)
        {
            var store = await ReachDataStore(reach, roles, permissions, name, writes, logger, ct).ConfigureAwait(false);
            if (!store.HasSucceeded(out var storeValue) || storeValue is not { } reference)
                return store.PassUp();

            var connection = await ReachStoreConnection(reach, roles, permissions, reference, writes, logger, ct).ConfigureAwait(false);
            if (!connection.IsSuccess)
                return connection;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    // A data store: visible to the caller, with the permission the run needs. Its reference carries the connection that serves it.
    private async Task<Result<DataStoreReference>> ReachDataStore(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, string name, bool writes, ILogger logger, CancellationToken ct)
    {
        var store = (await _dataStores.GetReference(name, ct).ConfigureAwait(false)).NoValueWhenMissing();
        if (!store.HasSucceeded(out var storeValue))
            return store;

        if (storeValue is null)
            return Refuse(logger, reach, roles, $"data store '{name}' is not visible to the caller").PassUp<DataStoreReference>();

        var needed = writes ? DataStoreWrite : DataStoreRead;
        return PermissionCoverage.Covers(permissions, needed)
            ? store
            : Refuse(logger, reach, roles, $"the roles do not carry {needed}, which {Verb(writes)} data store '{name}' needs").PassUp<DataStoreReference>();
    }

    // The connection that serves a data store, read by its id as the caller (FDW-8247, FDW-8269): visible, with the permission the run needs. Every store the
    // start reaches is judged this way, whether a data set's source, a Graph data set or the pipeline itself reaches it. A caller that cannot see the
    // connection is told its id, not its name. A store whose row states no connection cannot be read either (the reads answer "the container's DataStore
    // carries no ConnectionId"), so the start refuses it. Only the connection's record is read: the live connection is asked nothing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReachStoreConnection(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, DataStoreReference store, bool writes, ILogger logger, CancellationToken ct)
    {
        // An abstract data store (FDW-8723) states no connection: it is planned, not built, so a start that reaches it is refused here.
        if (store.ConnectionId is not { } connectionId || connectionId == Guid.Empty)
            return Refuse(logger, reach, roles, $"data store '{store.Name}' states no connection");

        // The connection's record only (FDW-8269, FDW-10803): its name and visibility are judged, never a filled member, so the read needs no
        // DescriptionLanguage. The level and the caller it reads for are unchanged.
        var connection = (await _connections.Get(connectionId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false)).NoValueWhenMissing();
        if (!connection.HasSucceeded(out var connectionValue))
            return connection.PassUp();

        if (connectionValue is null)
            return Refuse(logger, reach, roles, $"connection {connectionId} of data store '{store.Name}' is not visible to the caller");

        var needed = writes ? ConnectionWrite : ConnectionRead;
        return PermissionCoverage.Covers(permissions, needed)
            ? Result.Succeeded()
            : Refuse(logger, reach, roles, $"the roles do not carry {needed}, which {Verb(writes)} connection '{connectionValue.Name}' of data store '{store.Name}' needs");
    }

    // The data store containers the pipeline's components and stages read or write (FDW-1103, FDW-1269): each must name its store, path
    // and container together.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReachContainers(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, ILogger logger, CancellationToken ct)
    {
        foreach (var container in reach.Containers)
        {
            var refused = await ReachContainer(reach, roles, permissions, container, logger, ct).ConfigureAwait(false);
            if (!refused.IsSuccess)
                return refused;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReachContainer(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, ReachedContainer reached, ILogger logger, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reached.DataStore) || string.IsNullOrWhiteSpace(reached.Path) || string.IsNullOrWhiteSpace(reached.Container))
            return Refuse(logger, reach, roles,
                $"container '{reached.Container}' must name its data store, path and container together (store '{reached.DataStore}', path '{reached.Path}')");

        var store = await ContainerStore(reach, roles, reached, logger, ct).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue) || storeValue is not { } reference)
            return store.PassUp();

        // A store the host declares has no configuration rows (FDW-10373): no connection row to be visible and no recorded tables. Only a maintenance
        // step gets this far with one, and ReachHostStores judges it. The maintenance command itself refuses a table that does not exist.
        if (reference.DeclaredByHost)
            return Result.Succeeded();

        var container = (await _dataStores.Get(reached.DataStore, reached.Path, reached.Container, ct).ConfigureAwait(false)).NoValueWhenMissing();
        if (!container.HasSucceeded(out var containerValue))
            return container.PassUp();

        if (containerValue is null)
        {
            var unrecorded = await Unrecorded(reach, roles, reached, logger, ct).ConfigureAwait(false);
            if (!unrecorded.IsSuccess)
                return unrecorded;
        }

        var needed = reached.Writes ? DataStoreWrite : DataStoreRead;
        if (!PermissionCoverage.Covers(permissions, needed))
            return Refuse(logger, reach, roles, $"the roles do not carry {needed}, which {Verb(reached.Writes)} data store '{reached.DataStore}' needs");

        // Why the connection too (FDW-8269): the container is read or written through the connection that serves its store, and nothing re-checks a
        // permission while the run goes, so the start judges that connection here as it does for a data set's source.
        return await ReachStoreConnection(reach, roles, permissions, reference, reached.Writes, logger, ct).ConfigureAwait(false);
    }

    // The stores the host declares that the pipeline's maintenance steps work on (FDW-10466): the roles carry the permissions maintenance requires on
    // any other data store, and the run acts for the global tenant. A store that is not found is not the host's, and the ETL gateway refuses it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReachHostStores<TOwner>(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, PipelineRunActor actor, IAuthenticationContext? runner,
        ILogger<TOwner> logger, CancellationToken ct)
    {
        var maintained = reach.Containers.Where(container => container.Maintains).Select(container => container.DataStore)
            .Concat(reach.MaintainedStores)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var name in maintained)
        {
            var store = (await _dataStores.GetReference(name, ct).ConfigureAwait(false)).NoValueWhenMissing();
            if (!store.HasSucceeded(out var storeValue))
                return store.PassUp();

            if (storeValue is not { DeclaredByHost: true })
                continue;

            var refused = await MaintainHostStore(reach, roles, permissions, name, actor, runner, logger, ct).ConfigureAwait(false);
            if (!refused.IsSuccess)
                return refused;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MaintainHostStore<TOwner>(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, string store, PipelineRunActor actor,
        IAuthenticationContext? runner, ILogger<TOwner> logger, CancellationToken ct)
    {
        foreach (var needed in (string[])[DataStoreWrite, ConnectionWrite])
        {
            if (!PermissionCoverage.Covers(permissions, needed))
                return Refuse(logger, reach, roles, $"the roles do not carry {needed}, which maintaining data store '{store}' needs");
        }

        // The identity the run will act with, not the caller: a schedule fires from a service credential, and its run acts in the schedule's tenant.
        var identity = runner is null
            ? await _writes.Identity(reach, roles, permissions, actor, logger, ct).ConfigureAwait(false)
            : Result<IAuthenticationContext>.Succeeded(runner);
        if (!identity.HasSucceeded(out var identityValue) || identityValue is null)
            return identity.PassUp();

        return HostStoreMaintenance.May(identityValue)
            ? Result.Succeeded()
            : Refuse(logger, reach, roles, HostStoreMaintenance.Refusal(store));
    }

    // The store of a container: visible to the caller, and one the host declared only for a maintenance step. Its reference carries the connection
    // that serves it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataStoreReference>> ContainerStore(
        PipelineReach reach, IReadOnlyList<string> roles, ReachedContainer reached, ILogger logger, CancellationToken ct)
    {
        var store = (await _dataStores.GetReference(reached.DataStore, ct).ConfigureAwait(false)).NoValueWhenMissing();
        if (!store.HasSucceeded(out var storeValue))
            return store;

        if (storeValue is null)
            return Refuse(logger, reach, roles, $"data store '{reached.DataStore}' is not visible to the caller").PassUp<DataStoreReference>();

        return storeValue.DeclaredByHost && !reached.Maintains
            ? Refuse(logger, reach, roles, $"data store '{reached.DataStore}' belongs to the platform and is not a pipeline {(reached.Writes ? "destination" : "source")}")
                .PassUp<DataStoreReference>()
            : store;
    }

    // A container the caller's recorded read did not find (FDW-7988): the start judges the setting, the store and the path the caller sees, and whether the
    // table is recorded where the caller cannot see it, and asks the connection nothing. A table that is not recorded is left for the run to look up when a step
    // first needs it. A judgment that broke, or a setting that could not be read, is returned as it is and never answered as a refusal.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Unrecorded(
        PipelineReach reach, IReadOnlyList<string> roles, ReachedContainer reached, ILogger logger, CancellationToken ct)
    {
        var judged = await _unrecorded.Judge(reached.DataStore, reached.Path, reached.Container, ct).ConfigureAwait(false);
        if (!judged.HasSucceeded(out var judgedValue) || judgedValue is not { } standing)
            return judged.PassUp();

        return standing.Refusal is { } refusal ? Refuse(logger, reach, roles, refusal) : Result.Succeeded();
    }

    private static string Verb(bool writes) => writes ? "writing" : "reading";

    [ReturnsResultCodes(20002)]
    private static Result Refuse(ILogger logger, PipelineReach reach, IReadOnlyList<string> roles, string reason)
        => Failure.From(EtlResultCodes.ByName("PipelineRunRefused"), logger, RefusalDetails(reach, roles, reason));

    private static ResultDetails RefusalDetails(PipelineReach reach, IReadOnlyList<string> roles, string reason)
        => ResultDetails.Create("PipelineName", reach.PipelineName, "RunRoles", roles.Count == 0 ? "no role" : string.Join(", ", roles), "Reason", reason);

    // A data set a run does not read, or does not write (FDW-8269): its own code, so a caller can tell a data set no run uses from roles that do not reach it.
    [ReturnsResultCodes(20007)]
    private static Result RefuseNotRun(ILogger logger, PipelineReach reach, IReadOnlyList<string> roles, ReachedDataSet dataSet, string reason)
        => Failure.From(EtlResultCodes.ByName("PipelineRunDataSetNotRunnable"), logger, ResultDetails.Create("PipelineName", reach.PipelineName, "RunRoles", roles.Count == 0 ? "no role" : string.Join(", ", roles), "DataSet", dataSet.Name)
                .With("Use", dataSet.Writes ? "written" : "read")
                .With("Reason", reason));

    // A source with no data store (FDW-8247): its own code, so a caller can tell a data set that cannot be read from roles that do not reach it.
    [ReturnsResultCodes(20006)]
    private static Result RefuseSourceWithNoStore(ILogger logger, PipelineReach reach, IReadOnlyList<string> roles, string dataSet, string source)
        => Failure.From(EtlResultCodes.ByName("PipelineRunSourceNamesNoDataStore"), logger, ResultDetails.Create("PipelineName", reach.PipelineName, "RunRoles", roles.Count == 0 ? "no role" : string.Join(", ", roles), "DataSet", dataSet)
                .With("Source", source));
}
