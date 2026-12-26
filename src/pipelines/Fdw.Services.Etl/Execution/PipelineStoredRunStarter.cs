using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>Starts the stored runs of this host that nobody has in hand (FDW-10331).</summary>
internal sealed class PipelineStoredRunStarter
{
    private const string PathName = "etl";
    private const string RequestContainer = "PipelineRunRequest";
    private const string RunContainer = "PipelineExecution";

    private readonly IServiceScopeFactory _scopes;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly IPipelineExecutionQueue _queue;
    private readonly IPipelineRunHolds _holds;
    private readonly IPipelineRunRequestStore _requests;
    private readonly PipelineAtOnceRecovery _atOnce;
    private readonly PipelineRunsInHand _inHand;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineStoredRunStarter"/> class.</summary>
    /// <param name="scopes">The scope factory.</param>
    /// <param name="pipelineRuns">The host's pipeline run settings.</param>
    /// <param name="queue">The execution queue.</param>
    /// <param name="holds">The runs held for approval.</param>
    /// <param name="requests">The stored requests.</param>
    /// <param name="atOnce">Ends interrupted at-once runs.</param>
    /// <param name="inHand">The runs in hand.</param>
    /// <param name="logger">The logger.</param>
    public PipelineStoredRunStarter(
        IServiceScopeFactory scopes,
        IHostPipelineRuns pipelineRuns,
        IPipelineExecutionQueue queue,
        IPipelineRunHolds holds,
        IPipelineRunRequestStore requests,
        PipelineAtOnceRecovery atOnce,
        PipelineRunsInHand inHand,
        ILogger<PipelineStoredRunStarter>? logger = null)
    {
        _scopes = scopes;
        _pipelineRuns = pipelineRuns;
        _queue = queue;
        _holds = holds;
        _requests = requests;
        _atOnce = atOnce;
        _inHand = inHand;
        _logger = logger ?? NullLogger<PipelineStoredRunStarter>.Instance;
    }

    /// <summary>Makes one pass over the stored runs, oldest first.</summary>
    /// <param name="liveFor">How long this copy has been live.</param>
    /// <param name="cancellationToken">The host's stopping token.</param>
    /// <returns>A task that completes with the pass.</returns>
    public async Task Start(TimeSpan liveFor, CancellationToken cancellationToken = default)
    {
        var read = await Read(liveFor, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } runs)
        {
            PipelineRunRecoveryLog.StoredRunsNotRead(_logger, read.CurrentMessage);
            return;
        }

        foreach (var run in runs.OrderBy(run => run.Item.CreatedAt))
        {
            try
            {
                await Settle(run, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                PipelineRunRecoveryLog.StoredRunNotStarted(_logger, run.Id, run.Item.Name, ex.Message);
            }
        }
    }

    // The authentication context set here ends with this method.
    private async Task<IGenericResult<IReadOnlyList<StoredRun>>> Read(TimeSpan liveFor, CancellationToken cancellationToken)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var services = scope.ServiceProvider;
            services.GetRequiredService<IAuthenticationContextAccessor>().Current = new SystemAuthenticationContext();
            if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
                return GenericResult<IReadOnlyList<StoredRun>>.Failure(PipelineRunRecoveryLog.StoreNotNamed(_logger));

            var host = await PipelineRunHost.IdOf(services, _logger, cancellationToken).ConfigureAwait(false);
            if (host.IsFailure)
                return host.ToNewResult<IReadOnlyList<StoredRun>>();

            var pass = new Reading(services, services.GetRequiredService<IDataGatewayProvider>().ByName(DataGatewayNames.HostServices), store, liveFor);
            var rows = await pass.Gateway.Execute<IEnumerable<EtlPipelineRunRequestRecord>>(
                Query.From<EtlPipelineRunRequestRecord>(store, PathName, RequestContainer).Where("HostId", host.Value).Build(), cancellationToken).ConfigureAwait(false);
            if (rows.IsFailure || rows.Value is null)
                return rows.ToNewResult<IReadOnlyList<StoredRun>>();

            var runs = new List<StoredRun>();
            foreach (var row in rows.Value.Where(row => !_inHand.Holds(row.ExecutionId)))
            {
                if (await Judge(pass, row, cancellationToken).ConfigureAwait(false) is { } run)
                    runs.Add(run);
            }

            return GenericResult<IReadOnlyList<StoredRun>>.Success(runs);
        }
    }

    private async Task<StoredRun?> Judge(Reading pass, EtlPipelineRunRequestRecord row, CancellationToken cancellationToken)
    {
        var item = await pass.Services.GetRequiredService<IExecutionTracker>().GetItem(row.ExecutionId, cancellationToken).ConfigureAwait(false);
        if (item.IsFailure || item.Value is not { } state || await WaitsForItsParent(pass, state, cancellationToken).ConfigureAwait(false))
            return null;

        var read = PipelineRunRequestJson.Read(row.ExecutionId, row.Request, row.HeldUntil, _logger);
        var run = new StoredRun(row.ExecutionId, row.TenantId, state, read.IsSuccess ? read.Value : null, read.CurrentMessage);
        return await IsOwn(pass, run, cancellationToken).ConfigureAwait(false) ? run : null;
    }

    // A run whose parent run is open and not in hand here ends with that parent.
    private async Task<bool> WaitsForItsParent(Reading pass, IExecutionItem run, CancellationToken cancellationToken)
    {
        if (run.State.IsTerminal || run.ParentId is not { } parentId || !OpenRunRecords.EndsWithParent(run) || _inHand.Holds(parentId))
            return false;

        var read = await pass.Services.GetRequiredService<IExecutionTracker>().GetItem(parentId, cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is not { } parent
            || (!parent.State.IsTerminal && string.Equals(parent.ItemType.Name, ExecutionItemTypes.Job.Name, StringComparison.Ordinal));
    }

    // The other slot's runs wait until the databases of a swap have caught up.
    private async Task<bool> IsOwn(Reading pass, StoredRun run, CancellationToken cancellationToken)
    {
        if (pass.Services.GetRequiredService<ISlotRole>().SlotName is not { } slot)
            return true;

        var rows = await pass.Gateway.Execute<IEnumerable<EtlPipelineExecutionRecord>>(
            Query.From<EtlPipelineExecutionRecord>(pass.Store, PathName, RunContainer).Where("Id", run.Id).Build(), cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure || rows.Value?.FirstOrDefault()?.ExecutingSlot is not { } accepted)
            return false;

        if (string.Equals(accepted, slot, StringComparison.Ordinal))
            return true;

        if (run.Request is not { StartsOnLiveCopy: true } request || !(run.Is(ExecutionStateTypes.Scheduled) || run.Is(ExecutionStateTypes.AwaitingApproval))
            || !await LiveLongEnough(pass, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var taken = await pass.Gateway.Execute<int>(
            Update.In<EtlPipelineExecutionSlot>(RunContainer).DataStore(pass.Store).Path(PathName).Where("Id", run.Id).Where("ExecutingSlot", accepted)
                .Value(new EtlPipelineExecutionSlot { ExecutingHost = pass.Services.GetRequiredService<IHostEnvironment>().ApplicationName, ExecutingSlot = slot }),
            cancellationToken).ConfigureAwait(false);
        if (taken.IsFailure || taken.Value < 1)
            return false;

        PipelineRunRecoveryLog.RunTakenOver(_logger, run.Id, request.PipelineName, accepted, slot);
        return true;
    }

    private async Task<bool> LiveLongEnough(Reading pass, CancellationToken cancellationToken)
    {
        var read = await pass.Services.GetRequiredService<IEffectiveSettingsProvider>()
            .Read<int>(SettingDefinitions.PipelineRunSlotTakeoverSeconds, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsSuccess && read.Value is { } stated && stated.TryGetValue(out var seconds) && seconds > 0)
            return pass.LiveFor >= TimeSpan.FromSeconds(seconds);

        PipelineRunRecoveryLog.SlotTakeoverNotSet(_logger, SettingDefinitions.PipelineRunSlotTakeoverSeconds);
        return false;
    }

    private async Task Settle(StoredRun run, CancellationToken cancellationToken)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>().Current = new SystemAuthenticationContext(run.TenantId);
            if (run.Is(ExecutionStateTypes.Scheduled))
            {
                await StartScheduled(scope.ServiceProvider, run, cancellationToken).ConfigureAwait(false);
            }
            else if (run.Request is { } request && run.Is(ExecutionStateTypes.AwaitingApproval))
            {
                if (_holds.Hold(request))
                    PipelineRunRecoveryLog.ApprovalWaitsAgain(_logger, run.Id, request.PipelineName);
            }
            else if (run.Request is { } atOnce && PipelineRunRequestStore.IsAtOnce(atOnce) && !_inHand.Holds(run.Id))
            {
                // Checked again: the run may have started since the rows were read.
                if (run.Item.State.IsTerminal || (await _atOnce.EndStoppedRun(run.TenantId, run.Id, cancellationToken).ConfigureAwait(false)).Settled)
                    _ = await _requests.Forget(run.Id, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task StartScheduled(IServiceProvider services, StoredRun run, CancellationToken cancellationToken)
    {
        if (run.Request is not { } request)
        {
            _ = await services.GetRequiredService<IPipelineRunAcceptance>().Refuse(run.Id, "RunRequestUnreadable", run.Unreadable, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (PipelineRunRequestStore.IsAtOnce(request))
        {
            await StartAtOnce(services, run, request, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!_pipelineRuns.HostsQueuedRuns)
            return;

        PipelineRunRecoveryLog.StoredRunStarted(_logger, run.Id, request.PipelineName);
        var queued = await _queue.Enqueue(request, cancellationToken).ConfigureAwait(false);
        if (!queued.IsAccepted)
            PipelineRunRecoveryLog.StoredRunNotStarted(_logger, run.Id, request.PipelineName, queued.Reason);
    }

    private async Task StartAtOnce(IServiceProvider services, StoredRun run, PipelineExecutionRequest request, CancellationToken cancellationToken)
    {
        PipelineRunRecoveryLog.StoredRunStarted(_logger, run.Id, request.PipelineName);
        var started = await services.GetRequiredService<IPipelineRuns>().Start(StartOf(run, request), cancellationToken).ConfigureAwait(false);
        if (started.IsFailure)
            _ = await services.GetRequiredService<IPipelineRunAcceptance>().Refuse(run.Id, "PipelineRunRefused", started.CurrentMessage, cancellationToken).ConfigureAwait(false);
    }

    private static PipelineStart StartOf(StoredRun run, PipelineExecutionRequest request) => new()
    {
        PipelineId = request.PipelineId,
        TriggerSource = request.TriggerSource,
        TenantId = run.TenantId,
        RunRoles = request.RunRoles,
        Parameters = [],
        ScheduleName = request.ScheduleName,
        ScheduleId = request.ScheduleId,
        TimeoutSeconds = request.TimeoutSeconds,
        TestRowsPerSource = request.TestRowsPerSource,
        AwaitCompletion = false,
        RequiredRunMode = request.RunMode,
        PersonId = request.PersonId,
        Opened = new PipelineStartOpened(run.Id, request.Parameters) { ReleasesHeldRun = true, IsStored = true, StartsOnLiveCopy = request.StartsOnLiveCopy },
    };

    private sealed record Reading(IServiceProvider Services, IDataGateway Gateway, string Store, TimeSpan LiveFor);

    private sealed record StoredRun(Guid Id, Guid TenantId, IExecutionItem Item, PipelineExecutionRequest? Request, string? Unreadable)
    {
        public bool Is(IExecutionStateType state) => string.Equals(Item.State.Name, state.Name, StringComparison.Ordinal);
    }
}
