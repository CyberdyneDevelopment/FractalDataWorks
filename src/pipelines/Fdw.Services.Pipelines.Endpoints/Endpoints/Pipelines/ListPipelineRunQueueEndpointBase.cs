using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Settings;
using Fdw.Services.Users;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Lists the pipeline runs in the ETL host's queue (FDW-3097): the runs in flight and the runs waiting, in the order they will start, each
/// waiting run with the reason it cannot start now. The list is the scheduler's own, not a reading of the run records. Each run says the key it claims, where its claim stands and, when the key is held,
/// the hold (FDW-8012), read from <see cref="IPipelineKeyHolds"/> in one read for all the listed keys, and who placed it, whose name a caller who may read users is shown.
/// </summary>
/// <remarks>
/// <para>
/// The route requires <c>pipelines:read</c> and has no anonymous branch for Develop builds. A platform administrator (one who may act on every
/// tenant) reads every tenant's runs. Anyone else reads their own tenant's runs only, and a request that carries no tenant is refused. For
/// that caller a run of another tenant that holds one of their runs back is not named, because its id is that
/// tenant's.
/// </para>
/// <para>
/// A run listed as in flight holds its place in the scheduler; that is not to say it is doing work. A run that waits for its claim, as one a hold on its key keeps waiting, is in flight with a claim state of
/// <c>Waiting</c>. When a listed run has a key and the holds cannot be read, the request is refused: the queue never answers as if no key were held. It is refused too when the persons who placed the holds cannot
/// be read for a caller who may read users.
/// </para>
/// <para>
/// It is a route of the host that runs pipelines. A host that does not run them has no queue to list.
/// </para>
/// </remarks>
public abstract class ListPipelineRunQueueEndpointBase : EndpointWithoutRequest<PipelineRunQueueResponse>
{
    private readonly PipelineRunScheduler _scheduler;
    private readonly RunningFlows _running;
    private readonly IPipelineKeyHolds _holds;
    private readonly PersonNames _people;

    /// <summary>Initializes a new instance of the <see cref="ListPipelineRunQueueEndpointBase"/> class.</summary>
    protected ListPipelineRunQueueEndpointBase(
        ILogger<ListPipelineRunQueueEndpointBase> logger, PipelineRunScheduler scheduler, RunningFlows running, IPipelineKeyHolds holds, IUserConfigurationProvider users, IAuthorizationService authorization)
    {
        EndpointLogger = logger;
        _scheduler = scheduler;
        _running = running;
        _holds = holds;
        _people = new PersonNames(users, authorization, logger.ForOwner<PersonNames>());
    }

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<ListPipelineRunQueueEndpointBase> EndpointLogger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/etl/queue");
        Policies("pipelines:read");
        Summary(s =>
        {
            s.Summary = "List the pipeline run queue";
            s.Description = "Returns the pipeline runs that are in flight and the ones waiting, in the order they will start: the caller's tenant's, or every tenant's for a platform administrator. A waiting run names why it cannot start now: the server, tenant or pipeline limit, a table a run in flight writes, or a run ahead of it.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(CancellationToken ct)
    {
        var reachesAll = Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User);
        var caller = RunTenant.Of(new ClaimsPrincipalAuthenticationContext(User));
        if (!reachesAll && caller is null)
        {
            OnNoTenant();
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(PipelinesAnswerLog<ListPipelineRunQueueEndpointBase>.ListPipelineRunQueueTheRunQueueIsListed(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Whether run events reach the hub on this tier is always stated (FDW-5242): a page picks the hub or this list from it, so a setting that cannot be read
        // refuses the request; it is never taken as off.
        var relay = await Resolve<IEffectiveSettingsProvider>().Read<bool>(SettingDefinitions.PipelineEventRelayEnabled, null, null, ct).ConfigureAwait(false);
        if (!relay.HasSucceeded(out var relayValue) || relayValue is not { } relayStated)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(relay, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!relayStated.TryGetValue(out var relayEnabled))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(PipelinesAnswerLog<ListPipelineRunQueueEndpointBase>.ListPipelineRunQueueRelaySettingNotRead(EndpointLogger, SettingDefinitions.PipelineEventRelayEnabled)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var refresh = await RefreshSecondsFor(caller, ct).ConfigureAwait(false);
        if (!refresh.HasSucceeded(out var refreshValue) || refreshValue is not { } refreshStated)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(refresh, HttpContext)).ConfigureAwait(false);
            return;
        }

        var snapshot = _scheduler.Snapshot();
        var owners = snapshot.Running.Concat(snapshot.Waiting).ToDictionary(entry => entry.Run.ExecutionId, entry => entry.Run.TenantId);
        PipelineRunQueueEntry[] running = [.. snapshot.Running.Where(entry => Reaches(entry, reachesAll, caller))];
        PipelineRunQueueEntry[] waiting = [.. snapshot.Waiting.Where(entry => Reaches(entry, reachesAll, caller))];
        var holds = await HeldOn([.. running, .. waiting], ct).ConfigureAwait(false);
        if (!holds.HasSucceeded(out var holdsValue) || holdsValue is not { } held)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(holds, HttpContext)).ConfigureAwait(false);
            return;
        }

        var response = new PipelineRunQueueResponse
        {
            Running = [.. running.Select(entry => Item(entry, reachesAll, caller, owners, _running, held))],
            Waiting = [.. waiting.Select(entry => Item(entry, reachesAll, caller, owners, _running, held))],
            RefreshSeconds = refreshStated.TryGetValue(out var refreshSeconds) ? refreshSeconds : null,
            RelayEnabled = relayEnabled,
        };
        OnQueueListed(caller, reachesAll, response.Running.Count, response.Waiting.Count);
        await Send.OkAsync(response, ct).ConfigureAwait(false);
    }

    /// <summary>Called when the request carries no tenant and its caller does not administer the platform. Override for custom logging.</summary>
    protected virtual void OnNoTenant() { }

    /// <summary>Called when the setting that says how often the queue is read again is not set or is not positive for the caller. Override for custom logging.</summary>
    protected virtual void OnRefreshNotSet(Guid? tenantId, string setting) { }

    /// <summary>Called when the queue is listed. Override for custom logging.</summary>
    protected virtual void OnQueueListed(Guid? tenantId, bool reachesAll, int running, int waiting) { }

    // The interval the setting gives the caller's scope; none is assumed, so a setting that is not set or not positive answers null and the page does not read again by itself.
    // A setting that cannot be read answers the read's own failure (FDW-8119); it is not "no interval".
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<StatedSetting<int>>> RefreshSecondsFor(Guid? tenantId, CancellationToken cancellationToken)
    {
        var read = await Resolve<IEffectiveSettingsProvider>().Read<int>(SettingDefinitions.LiveViewRefreshSeconds, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
        {
            return read;
        }

        if (stated.TryGetValue(out var seconds) && seconds > 0)
        {
            return read;
        }

        OnRefreshNotSet(tenantId, SettingDefinitions.LiveViewRefreshSeconds);
        return Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Nothing);
    }

    private static bool Reaches(PipelineRunQueueEntry entry, bool reachesAll, Guid? caller) => reachesAll || entry.Run.TenantId == caller;

    // One read of the holds for every listed run's key, none when no listed run has one, and then one read of the persons who placed those that stand. A caller who has gone away is a cancel, never a failed read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyHoldResponse>>> HeldOn(IReadOnlyList<PipelineRunQueueEntry> listed, CancellationToken cancellationToken)
    {
        PipelineTenantKey[] keys = [.. listed.Select(KeyOf).OfType<PipelineTenantKey>().Distinct()];
        if (keys.Length == 0)
        {
            return Result<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyHoldResponse>>.Succeeded(new Dictionary<PipelineTenantKey, PipelineKeyHoldResponse>());
        }

        var standing = await _holds.Standing(keys, cancellationToken).ConfigureAwait(false);
        if (standing.IsCancelled) return standing.PassUp<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyHoldResponse>>();
        if (!standing.HasSucceeded(out var standingValue) || standingValue is not { } held)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Failure.From([PipelinesAnswerLog<ListPipelineRunQueueEndpointBase>.ListPipelineRunQueueHoldsNotRead(EndpointLogger), .. standing.PassUp().Messages]);
        }

        var people = await _people.Read([.. held.Values.Select(hold => hold.HeldBy)], User, cancellationToken).ConfigureAwait(false);
        if (!people.HasSucceeded(out var peopleValue) || peopleValue is not { } names)
        {
            return people.PassUp<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyHoldResponse>>();
        }

        return Result<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyHoldResponse>>.Succeeded(held.ToDictionary(pair => pair.Key, pair => names.Answer(pair.Value)));
    }

    // A hold is a tenant's, so a run of no tenant has no key to look one up by.
    private static PipelineTenantKey? KeyOf(PipelineRunQueueEntry entry) =>
        entry is { Run.TenantId: { } tenant, StatedKey: { } key } ? new PipelineTenantKey(tenant, key) : null;

    private static PipelineKeyHoldResponse? HoldOn(PipelineRunQueueEntry entry, IReadOnlyDictionary<PipelineTenantKey, PipelineKeyHoldResponse> held) =>
        KeyOf(entry) is { } key && held.TryGetValue(key, out var hold) ? hold : null;

    private static PipelineRunQueueItemResponse Item(
        PipelineRunQueueEntry entry,
        bool reachesAll,
        Guid? caller,
        Dictionary<Guid, Guid?> owners,
        RunningFlows running,
        IReadOnlyDictionary<PipelineTenantKey, PipelineKeyHoldResponse> held)
    {
        var blockedBy = BlockerOf(entry.Waiting, reachesAll, caller, owners);
        return WithFigures(new PipelineRunQueueItemResponse
        {
            ExecutionId = entry.Run.ExecutionId,
            PipelineId = entry.Run.PipelineId,
            PipelineName = entry.Run.PipelineName,
            TenantId = entry.Run.TenantId,
            QueuedAt = entry.QueuedAt,
            StartedAt = entry.StartedAt,
            WaitReason = entry.Waiting?.Reason.Name,
            Limit = entry.Waiting?.Limit,
            BlockedByExecutionId = blockedBy,
            Table = blockedBy is null ? null : entry.Waiting?.Table,
            HeldUntil = entry.Waiting?.HeldUntil,
            Key = entry.StatedKey,
            ClaimState = entry.ClaimState?.Name,
            Hold = HoldOn(entry, held),
        }, entry, running);
    }

    // Only a run in flight has components, links and figures; one that waits for its turn has not begun, and a run the host does not follow yet answers none, not an
    // empty list or zero (FDW-3382, FDW-3778). The figures are read once, at one time, so the run's totals agree with its components and links (FDW-5232).
    private static PipelineRunQueueItemResponse WithFigures(PipelineRunQueueItemResponse item, PipelineRunQueueEntry entry, RunningFlows running)
    {
        if (entry.Waiting is not null
            || running.Components(entry.Run.ExecutionId) is not { } components
            || running.Links(entry.Run.ExecutionId) is not { } links)
        {
            return item;
        }

        var memory = FlowLiveResponses.Memory(components, links);
        item.Components = FlowLiveResponses.Components(components, links);
        item.Links = FlowLiveResponses.Links(links);
        item.SampledAt = DateTimeOffset.UtcNow;
        item.QueuedBytes = memory.QueuedBytes;
        item.HeldBytes = memory.HeldBytes;
        item.TotalBytes = memory.TotalBytes;
        item.BytesMeasure = FlowLiveResponses.EstimatedValueBytes;
        return item;
    }

    // The run that holds this one back, named only when the caller reaches it: every run for a platform administrator, the caller's tenant's
    // own otherwise.
    private static Guid? BlockerOf(PipelineRunBlock? block, bool reachesAll, Guid? caller, Dictionary<Guid, Guid?> owners) =>
        block is { BlockedByExecutionId: { } by } && owners.TryGetValue(by, out var owner) && (reachesAll || owner == caller) ? by : null;
}
