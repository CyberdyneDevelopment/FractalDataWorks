using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Keeps the request of every pipeline run the host accepts and has not started in etl.PipelineRunRequest, and reads the runs that were accepted and not
/// started back when the host starts (FDW-3216). The table is the engine's alone: the request holds the values callers give a run, which are never written
/// to a run's record or events, so no screen or API lists it. A run that is Scheduled or AwaitingApproval on its execution record is unstarted; the record,
/// not the row, says so, and a row whose run has moved on is stale and is removed, never started.
/// </summary>
public sealed class PipelineRunRequestStore : IPipelineRunRequestStore
{
    // The parameter of a restarted run's execution item that states the run it restarts; RunStream follows it back to the first run of the chain (FDW-8038).
    internal const string ContinuesRunParameter = "ContinuesRun";

    private const string PathName = "etl";
    private const string ContainerName = "PipelineRunRequest";
    private const string MetricsContainerName = "PipelineExecution";
    private const int PageSize = 100;

    private readonly IServiceScopeFactory _scopes;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunRequestStore"/> class.</summary>
    /// <param name="scopes">Makes the scope each call works in, since the data gateways and the execution tracker are scoped.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger.</param>
    public PipelineRunRequestStore(IServiceScopeFactory scopes, IHostPipelineRuns pipelineRuns, ILogger<PipelineRunRequestStore>? logger = null)
    {
        _scopes = scopes;
        _pipelineRuns = pipelineRuns;
        _logger = logger ?? NullLogger<PipelineRunRequestStore>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Record(PipelineExecutionRequest request, CancellationToken cancellationToken = default)
    {
        if (request.TenantId is not { } tenantId)
        {
            return GenericResult.Failure(PipelineRunRecoveryLog.RunHasNoTenant(_logger, request.ExecutionId, request.PipelineName));
        }

        var text = PipelineRunRequestJson.Write(request, _logger);
        if (text.IsFailure || text.Value is null)
        {
            return text;
        }

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, tenantId);
            var open = Open(scope.ServiceProvider);
            if (open.IsFailure)
            {
                return open;
            }

            var host = await PipelineRunHost.IdOf(scope.ServiceProvider, _logger, cancellationToken).ConfigureAwait(false);
            return host.IsFailure
                ? host
                : await Save(open.Value.Gateway, open.Value.Store, new Stamp(request.ExecutionId, tenantId, request.PersonId, host.Value, request.HeldUntil), text.Value, 0, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<IGenericResult> RecordHeld(PipelineExecutionRequest request, DateTimeOffset heldUntil, CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, request.TenantId);
            var open = Open(scope.ServiceProvider);
            if (open.IsFailure)
            {
                return open;
            }

            var held = await open.Value.Gateway.Execute<int>(
                Update.In<EtlPipelineRunRequestHold>(ContainerName).DataStore(open.Value.Store).Path(PathName)
                    .Where("ExecutionId", request.ExecutionId)
                    .Value(new EtlPipelineRunRequestHold { HeldUntil = heldUntil }),
                cancellationToken).ConfigureAwait(false);
            return held.IsSuccess && held.Value > 0
                ? GenericResult.Success()
                : GenericResult.Failure(PipelineRunRecoveryLog.RequestNotWritten(_logger, request.ExecutionId, held.IsSuccess ? "the run has no stored request" : held.CurrentMessage));
        }
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Forget(Guid executionId, CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, null);
            var open = Open(scope.ServiceProvider);
            return open.IsFailure ? open : await Remove(open.Value.Gateway, open.Value.Store, executionId, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<IGenericResult<PipelineExecutionRequest>> StartAgain(InterruptedRun run, CancellationToken cancellationToken = default)
    {
        var old = run.Request;

        // A stored request with the empty tenant is a run with no tenant (FDW-7989): it is not started again, and no tenant is guessed for it.
        if (old.TenantId is not { } tenantId || tenantId == Guid.Empty)
        {
            return GenericResult<PipelineExecutionRequest>.Failure(PipelineRunRecoveryLog.RunHasNoTenant(_logger, old.ExecutionId, old.PipelineName));
        }

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, tenantId);
            var open = Open(scope.ServiceProvider);
            if (open.IsFailure)
            {
                return open.ToNewResult<PipelineExecutionRequest>();
            }

            var restart = await PrepareRestart(scope.ServiceProvider, open.Value.Store, run, tenantId, cancellationToken).ConfigureAwait(false);
            return restart.IsFailure || restart.Value is not { } prepared
                ? restart.ToNewResult<PipelineExecutionRequest>()
                : await Replace(scope.ServiceProvider.GetRequiredService<IExecutionItemTransactions>(), prepared, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<CommittedLoad>>> CommittedLoads(InterruptedRun run, CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, run.Request.TenantId);
            var tracking = await RunTrackingReader.Read(scope.ServiceProvider.GetRequiredService<IExecutionTracker>(), run.Request.ExecutionId, cancellationToken).ConfigureAwait(false);
            if (tracking.IsFailure || tracking.Value is null)
            {
                return GenericResult<IReadOnlyList<CommittedLoad>>.Failure(PipelineRunRecoveryLog.CommittedLoadsNotRead(_logger, run.Request.ExecutionId, tracking.CurrentMessage));
            }

            // Why a flag the records do not state counts as not repeating: a retry over a load that may add its rows again is refused, and the refusal says so.
            var loads = new List<CommittedLoad>();
            foreach (var component in tracking.Value.Stages.SelectMany(stage => stage.Components))
            {
                if (component.RowsCommitted is { } rows && rows > 0)
                {
                    loads.Add(new CommittedLoad(component.Name, rows, component.RepeatsToSameResult == true));
                }
            }

            return GenericResult<IReadOnlyList<CommittedLoad>>.Success(loads);
        }
    }

    /// <inheritdoc />
    public async Task<IGenericResult> GiveUp(InterruptedRun run, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return GenericResult.Failure(PipelineRunRecoveryLog.GiveUpReasonRequired(_logger));

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, run.Request.TenantId);
            var open = Open(scope.ServiceProvider);
            if (open.IsFailure)
            {
                return open;
            }

            await CloseMetrics(open.Value.Gateway, open.Value.Store, run.Request.ExecutionId, ExecutionStateTypes.Interrupted, reason, cancellationToken).ConfigureAwait(false);
            var closed = await Records(scope.ServiceProvider, open.Value.Store)
                .Close(run.Request.ExecutionId, ExecutionStateTypes.Interrupted, "ServerStopped", reason, cancellationToken).ConfigureAwait(false);
            return closed.IsFailure
                ? GenericResult.Failure(PipelineRunRecoveryLog.RecordNotClosed(_logger, run.Request.ExecutionId, closed.CurrentMessage))
                : await Remove(open.Value.Gateway, open.Value.Store, run.Request.ExecutionId, cancellationToken).ConfigureAwait(false);
        }
    }

    private OpenRunRecords Records(IServiceProvider services, string store) => OpenRunRecords.Of(services, store, _logger);

    // The metrics row ends in the state its execution record ends in, with the reason (FDW-3787).
    private async Task CloseMetrics(IDataGateway gateway, string store, Guid executionId, IExecutionStateType state, string reason, CancellationToken cancellationToken)
    {
        var updated = await gateway.Execute<int>(MetricsEnd(store, executionId, state, DateTimeOffset.UtcNow, reason), cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            PipelineRunRecoveryLog.MetricsNotWritten(_logger, executionId, updated.CurrentMessage);
        }
    }

    private static DataGatewayCall MetricsEnd(string store, Guid executionId, IExecutionStateType state, DateTimeOffset endedAt, string reason) =>
        Update.In<ExecutionUpdateRecord>(MetricsContainerName).DataStore(store).Path(PathName).Where("Id", executionId)
            .Value(new ExecutionUpdateRecord { Status = state.Name, CompletedAt = endedAt, ErrorMessage = reason });

    // Every read of a restart, before its transaction opens.
    private async Task<IGenericResult<Restart>> PrepareRestart(IServiceProvider services, string store, InterruptedRun run, Guid tenantId, CancellationToken cancellationToken)
    {
        var old = run.Request;
        var host = await PipelineRunHost.IdOf(services, _logger, cancellationToken).ConfigureAwait(false);
        if (host.IsFailure)
        {
            return host.ToNewResult<Restart>();
        }

        // The restarted run is a run of the Queued mode (this store keeps the Queued mode's requests); its row states where it came from like any other (FDW-6519).
        var origin = services.GetRequiredService<IPipelineRunOrigins>().Of(old.PersonId, PipelineRunModes.ByName("Queued").Name);
        if (origin.IsFailure || origin.Value is not { } stated)
        {
            return origin.ToNewResult<Restart>();
        }

        var again = Again(old);
        var text = PipelineRunRequestJson.Write(again, _logger);
        if (text.IsFailure || text.Value is not { } kept)
        {
            return text.ToNewResult<Restart>();
        }

        var open = await Records(services, store).Hold(old.ExecutionId, cancellationToken).ConfigureAwait(false);
        if (open.IsFailure || open.Value is not { } records)
        {
            return GenericResult.Caused(open, PipelineRunRecoveryLog.StartAgainFailed(_logger, old.ExecutionId, open.CurrentMessage)).ToNewResult<Restart>();
        }

        return GenericResult<Restart>.Success(new Restart(
            store,
            old.ExecutionId,
            again,
            new EtlPipelineExecutionRecord
            {
                Id = again.ExecutionId, PipelineName = again.PipelineName, TenantId = tenantId, ScheduleName = again.ScheduleName, Status = ExecutionStateTypes.Scheduled.Name,
                ActingPersonId = stated.ActingPersonId, RunMode = stated.RunMode, ExecutingHost = stated.ExecutingHost, ExecutingSlot = stated.ExecutingSlot,
            },
            new EtlPipelineRunRequestRecord { ExecutionId = again.ExecutionId, TenantId = tenantId, PersonId = again.PersonId, Request = kept, Restarts = run.Restarts + 1, HostId = host.Value },
            records));
    }

    private static PipelineExecutionRequest Again(PipelineExecutionRequest old) => new()
    {
        ExecutionId = Guid.CreateVersion7(),
        PipelineId = old.PipelineId,
        PipelineName = old.PipelineName,
        TriggerSource = old.TriggerSource,
        ScheduleName = old.ScheduleName,
        ScheduleId = old.ScheduleId,
        TenantId = old.TenantId,
        RunRoles = old.RunRoles,
        Parameters = old.Parameters,
        TestRowsPerSource = old.TestRowsPerSource,
        TimeoutSeconds = old.TimeoutSeconds,
        // Why the person of the old request: a restart is the old request continued, so the run acts as the person it acted as; without it a restarted run would act as nobody (FDW-6137).
        PersonId = old.PersonId,
        // Why what the old run was given: the restarted run is a new execution, and its record says what it was given as the first one's did (FDW-9639).
        GivenParameters = old.GivenParameters,
        // Why the first run of the chain, not the run just cut off: a run that is itself a restart carries the chain's first run, so the claims of every step are found in one place (FDW-6139).
        ContinuesRun = old.ContinuesRun is { } first ? first : old.ExecutionId,
        StartsOnLiveCopy = old.StartsOnLiveCopy,
        IsStored = true,
    };

    // The old run ends and the new one is stored in one transaction (FDW-10398).
    private async Task<IGenericResult<PipelineExecutionRequest>> Replace(IExecutionItemTransactions items, Restart restart, CancellationToken cancellationToken)
    {
        var endedAt = DateTimeOffset.UtcNow;
        var reason = $"The server stopped while the run was running; started again as run {restart.Request.ExecutionId}";
        var written = await items.Write(
            [
                ItemOf(restart, endedAt),
                .. restart.Open.Select(record => ExecutionItemWrite.Changing(record) with
                {
                    End = new ExecutionItemEnd(OpenRunRecords.EndOf(record.Item.State, ExecutionStateTypes.Interrupted), endedAt, "ServerStopped", reason),
                }),
            ],
            (unit, token) => ReplaceRows(unit, restart, MetricsEnd(restart.Store, restart.OldRun, ExecutionStateTypes.Interrupted, endedAt, reason), token),
            cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return GenericResult.Caused(written, PipelineRunRecoveryLog.StartAgainFailed(_logger, restart.OldRun, written.CurrentMessage)).ToNewResult<PipelineExecutionRequest>();
        }

        PipelineRunRecoveryLog.OpenRecordsClosed(_logger, restart.OldRun, restart.Open.Count, ExecutionStateTypes.Interrupted.Name);
        return GenericResult<PipelineExecutionRequest>.Success(restart.Request);
    }

    private static ExecutionItemWrite ItemOf(Restart restart, DateTimeOffset at) =>
        ExecutionItemWrite.Starting(
            new ExecutionItemStart(
                restart.Request.ExecutionId, ExecutionItemTypes.Job, $"{restart.Request.PipelineName}_{at.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}", ExecutionStateTypes.Scheduled)
            {
                TenantId = restart.Request.TenantId,
                SubjectId = restart.Request.PipelineId,
                CorrelationId = Guid.NewGuid().ToString("N"),
                TriggerSource = restart.Request.TriggerSource,
                Parameters = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["PipelineName"] = restart.Request.PipelineName,
                    [ContinuesRunParameter] = restart.OldRun,
                },
            },
            null);

    // The old request first: of two starts of one run, the second finds none and writes nothing.
    private async Task<IGenericResult> ReplaceRows(IDataGatewayTransaction unit, Restart restart, DataGatewayCall oldMetrics, CancellationToken cancellationToken)
    {
        var removed = await unit.Execute<int>(
            Delete.From(ContainerName).DataStore(restart.Store).Path(PathName).Where("ExecutionId", restart.OldRun).Build(), cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            return removed;
        }

        if (removed.Value != 1)
        {
            return GenericResult.Failure(PipelineRunRecoveryLog.RunAlreadyReplaced(_logger, restart.OldRun));
        }

        var metrics = await unit.Execute<int>(
            Insert.Into<EtlPipelineExecutionRecord>(MetricsContainerName).DataStore(restart.Store).Path(PathName).Value(restart.Metrics), cancellationToken).ConfigureAwait(false);
        if (metrics.IsFailure)
        {
            return metrics;
        }

        var stored = await unit.Execute<int>(
            Insert.Into<EtlPipelineRunRequestRecord>(ContainerName).DataStore(restart.Store).Path(PathName).Value(restart.Stored), cancellationToken).ConfigureAwait(false);
        return stored.IsFailure ? stored : await unit.Execute<int>(oldMetrics, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<PipelineRunRecovery>> Recover(CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, null);
            var open = Open(scope.ServiceProvider);
            if (open.IsFailure)
            {
                return open.ToNewResult<PipelineRunRecovery>();
            }

            var host = await PipelineRunHost.IdOf(scope.ServiceProvider, _logger, cancellationToken).ConfigureAwait(false);
            if (host.IsFailure)
            {
                return host.ToNewResult<PipelineRunRecovery>();
            }

            var tracker = scope.ServiceProvider.GetRequiredService<IExecutionTracker>();
            var keys = await Keys(open.Value.Gateway, open.Value.Store, cancellationToken).ConfigureAwait(false);
            if (keys.IsFailure || keys.Value is null)
            {
                return keys.ToNewResult<PipelineRunRecovery>();
            }

            var unstamped = keys.Value.Count(key => key.HostId is null);
            if (unstamped > 0)
            {
                PipelineRunRecoveryLog.RequestsWithoutHost(_logger, unstamped);
            }

            var rows = await Rows(open.Value.Gateway, open.Value.Store, host.Value, cancellationToken).ConfigureAwait(false);
            if (rows.IsFailure || rows.Value is null)
            {
                return rows.ToNewResult<PipelineRunRecovery>();
            }

            var own = await OfThisSlot(
                open.Value.Gateway, open.Value.Store, rows.Value, scope.ServiceProvider.GetRequiredService<ISlotRole>().SlotName, cancellationToken).ConfigureAwait(false);
            if (own.IsFailure || own.Value is null)
            {
                return own.ToNewResult<PipelineRunRecovery>();
            }

            var unstarted = await Classify(scope.ServiceProvider, tracker, open.Value.Gateway, open.Value.Store, own.Value, cancellationToken).ConfigureAwait(false);
            if (unstarted.IsFailure || unstarted.Value is null)
            {
                return unstarted.ToNewResult<PipelineRunRecovery>();
            }

            var without = await WithoutRow(tracker, keys.Value.Select(key => key.ExecutionId).ToHashSet(), cancellationToken).ConfigureAwait(false);
            return without.IsFailure
                ? without.ToNewResult<PipelineRunRecovery>()
                : GenericResult<PipelineRunRecovery>.Success(
                    new PipelineRunRecovery(unstarted.Value.Waiting, unstarted.Value.Approvals, unstarted.Value.Interrupted, without.Value));
        }
    }

    // What a stored request is stamped with: the run it is for, the run's tenant, the person it acts as, the host that accepted it (FDW-4084) and the time a run started due later is held until.
    private sealed record Stamp(Guid ExecutionId, Guid TenantId, Guid? PersonId, Guid HostId, DateTimeOffset? HeldUntil = null);

    // The new run, its rows and the open records of the run it replaces.
    private sealed record Restart(
        string Store, Guid OldRun, PipelineExecutionRequest Request, EtlPipelineExecutionRecord Metrics, EtlPipelineRunRequestRecord Stored, IReadOnlyList<HeldExecutionItem> Open);

    private sealed record Unstarted(
        IReadOnlyList<PipelineExecutionRequest> Waiting, IReadOnlyList<PipelineExecutionRequest> Approvals, IReadOnlyList<InterruptedRun> Interrupted);

    // The gateway and the name of the operational store the table is in; a host that names none cannot keep or read a request.
    private IGenericResult<(IDataGateway Gateway, string Store)> Open(IServiceProvider services)
    {
        var store = _pipelineRuns.OperationalConnection;
        return string.IsNullOrWhiteSpace(store)
            ? GenericResult<(IDataGateway Gateway, string Store)>.Failure(PipelineRunRecoveryLog.StoreNotNamed(_logger))
            : GenericResult<(IDataGateway Gateway, string Store)>.Success((services.GetRequiredService<IDataGatewayProvider>().ByName(DataGatewayNames.HostServices), store));
    }

    // A run accepted a second time (one approved after it was held for approval) already has its row: the row's request is rewritten.
    private async Task<IGenericResult> Save(
        IDataGateway gateway, string store, Stamp stamp, string text, int restarts, CancellationToken cancellationToken)
    {
        var executionId = stamp.ExecutionId;
        var inserted = await gateway.Execute<int>(
            Insert.Into<EtlPipelineRunRequestRecord>(ContainerName).DataStore(store).Path(PathName)
                .Value(new EtlPipelineRunRequestRecord { ExecutionId = executionId, TenantId = stamp.TenantId, PersonId = stamp.PersonId, Request = text, HeldUntil = stamp.HeldUntil, Restarts = restarts, HostId = stamp.HostId }),
            cancellationToken).ConfigureAwait(false);
        if (inserted.IsSuccess)
        {
            return GenericResult.Success();
        }

        var rewritten = await gateway.Execute<int>(
            Update.In<EtlPipelineRunRequestText>(ContainerName).DataStore(store).Path(PathName)
                .Where("ExecutionId", executionId)
                .Value(new EtlPipelineRunRequestText { Request = text }),
            cancellationToken).ConfigureAwait(false);
        return rewritten.IsSuccess && rewritten.Value > 0
            ? GenericResult.Success()
            : GenericResult.Failure(PipelineRunRecoveryLog.RequestNotWritten(_logger, executionId, inserted.CurrentMessage));
    }

    private async Task<IGenericResult> Remove(IDataGateway gateway, string store, Guid executionId, CancellationToken cancellationToken)
    {
        var removed = await gateway.Execute<int>(
            Delete.From(ContainerName).DataStore(store).Path(PathName).Where("ExecutionId", executionId).Build(), cancellationToken).ConfigureAwait(false);
        return removed.IsSuccess
            ? GenericResult.Success()
            : GenericResult.Failure(PipelineRunRecoveryLog.RequestNotRemoved(_logger, executionId, removed.CurrentMessage));
    }

    // Only the rows that name this host (FDW-4084): another host's queued and running runs are never read, so they are never started or cut off here.
    private static async Task<IGenericResult<IReadOnlyList<EtlPipelineRunRequestRecord>>> Rows(IDataGateway gateway, string store, Guid hostId, CancellationToken cancellationToken)
    {
        var read = await gateway.Execute<IEnumerable<EtlPipelineRunRequestRecord>>(
            Query.From<EtlPipelineRunRequestRecord>(store, PathName, ContainerName).Where("HostId", hostId).Build(), cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is null
            ? read.ToNewResult<IReadOnlyList<EtlPipelineRunRequestRecord>>()
            : GenericResult<IReadOnlyList<EtlPipelineRunRequestRecord>>.Success([.. read.Value]);
    }

    // The rows of the runs this copy's slot accepted (FDW-8432). Both copies of an A/B slot app are one host by name, so the rows of a store the copies
    // share, or rows carried from the other slot's store after a swap, name the other copy's runs too, and taking them up would start again, or close as
    // interrupted, runs that copy is still running. A run's slot is the one its metrics row states (written as the run is accepted). A row whose run states
    // another slot, or none, is left as it is and logged: nothing guesses whose it is. A host that is not on a slot takes up every row of the host, as before.
    private async Task<IGenericResult<IReadOnlyList<EtlPipelineRunRequestRecord>>> OfThisSlot(
        IDataGateway gateway, string store, IReadOnlyList<EtlPipelineRunRequestRecord> rows, string? slot, CancellationToken cancellationToken)
    {
        if (slot is null)
        {
            return GenericResult<IReadOnlyList<EtlPipelineRunRequestRecord>>.Success(rows);
        }

        var own = new List<EtlPipelineRunRequestRecord>();
        foreach (var row in rows)
        {
            var read = await gateway.Execute<IEnumerable<EtlPipelineExecutionRecord>>(
                Query.From<EtlPipelineExecutionRecord>(store, PathName, MetricsContainerName).Where("Id", row.ExecutionId).Build(), cancellationToken).ConfigureAwait(false);
            if (read.IsFailure || read.Value is null)
            {
                return read.ToNewResult<IReadOnlyList<EtlPipelineRunRequestRecord>>();
            }

            var accepted = read.Value.Select(metrics => metrics.ExecutingSlot).SingleOrDefault();
            if (string.Equals(accepted, slot, StringComparison.Ordinal))
            {
                own.Add(row);
            }
            else if (accepted is null)
            {
                PipelineRunRecoveryLog.RunWithoutSlotLeft(_logger, row.ExecutionId, slot);
            }
            else
            {
                PipelineRunRecoveryLog.RunOfAnotherSlotLeft(_logger, row.ExecutionId, accepted, slot);
            }
        }

        return GenericResult<IReadOnlyList<EtlPipelineRunRequestRecord>>.Success(own);
    }

    // Which run each row is for and which host accepted it, across every host: only to count the rows that name no host and to tell another host's queued run from a run with no
    // request. Nothing is started, cut off or closed from it.
    private static async Task<IGenericResult<IReadOnlyList<EtlPipelineRunRequestKey>>> Keys(IDataGateway gateway, string store, CancellationToken cancellationToken)
    {
        var read = await gateway.Execute<IEnumerable<EtlPipelineRunRequestKey>>(
            Query.From<EtlPipelineRunRequestKey>(store, PathName, ContainerName).Build(), cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is null
            ? read.ToNewResult<IReadOnlyList<EtlPipelineRunRequestKey>>()
            : GenericResult<IReadOnlyList<EtlPipelineRunRequestKey>>.Success([.. read.Value]);
    }

    // Splits the stored requests by what their run is now. A run that is Scheduled is waiting, one that is AwaitingApproval waits for approval, oldest first
    // by when the run was made; any other run has moved on, so its request is stale and removed. A run whose record cannot be read keeps its request.
    private async Task<IGenericResult<Unstarted>> Classify(
        IServiceProvider services, IExecutionTracker tracker, IDataGateway gateway, string store, IReadOnlyList<EtlPipelineRunRequestRecord> rows, CancellationToken cancellationToken)
    {
        var found = new List<(EtlPipelineRunRequestRecord Row, IExecutionItem Item)>();
        foreach (var row in rows)
        {
            var item = await tracker.GetItem(row.ExecutionId, cancellationToken).ConfigureAwait(false);
            if (item.IsFailure || item.Value is null)
            {
                PipelineRunRecoveryLog.RunRecordUnreadable(_logger, row.ExecutionId, item.CurrentMessage);
            }
            else if (IsKept(item.Value))
            {
                found.Add((row, item.Value));
            }
            else
            {
                PipelineRunRecoveryLog.StaleRequestRemoved(_logger, row.ExecutionId, item.Value.State.Name);
                await EndOpenMetrics(gateway, store, item.Value, cancellationToken).ConfigureAwait(false);
                _ = await Remove(gateway, store, row.ExecutionId, cancellationToken).ConfigureAwait(false);
            }
        }

        var ended = await EndWithTheirParents(services, tracker, gateway, store, [.. found.Select(pair => pair.Item)], cancellationToken).ConfigureAwait(false);
        return await Sort(services, tracker, gateway, store, [.. found.Where(pair => !ended.Contains(pair.Item.Id))], cancellationToken).ConfigureAwait(false);
    }

    // Ends the runs whose parent run was stopped, and returns them.
    private async Task<HashSet<Guid>> EndWithTheirParents(
        IServiceProvider services, IExecutionTracker tracker, IDataGateway gateway, string store, IReadOnlyList<IExecutionItem> runs, CancellationToken cancellationToken)
    {
        var cutOff = runs.Where(IsCutOff).Select(run => run.Id).ToHashSet();
        var ended = new List<IExecutionItem>();
        foreach (var run in runs)
        {
            if (await EndsWithItsParent(tracker, run, cutOff, cancellationToken).ConfigureAwait(false))
            {
                ended.Add(run);
            }
        }

        // The recovery of a cut-off run closes the records of the runs under it, and the run started again starts its own.
        await ForgetWithTheirParents(
            gateway, store, ended,
            (run, reason) => run.ParentId is { } parent && cutOff.Contains(parent)
                ? Task.FromResult(GenericResult.Success())
                : Records(services, store).Close(run.Id, ExecutionStateTypes.Interrupted, "ServerStopped", reason, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        return [.. ended.Select(run => run.Id)];
    }

    // Sorts the kept requests, oldest first, by what the next start does with them.
    private async Task<IGenericResult<Unstarted>> Sort(
        IServiceProvider services, IExecutionTracker tracker, IDataGateway gateway, string store, IReadOnlyList<(EtlPipelineRunRequestRecord Row, IExecutionItem Item)> kept,
        CancellationToken cancellationToken)
    {
        var waiting = new List<PipelineExecutionRequest>();
        var approvals = new List<PipelineExecutionRequest>();
        var interrupted = new List<InterruptedRun>();
        foreach (var (row, item) in kept.OrderBy(pair => pair.Item.CreatedAt))
        {
            var request = PipelineRunRequestJson.Read(row.ExecutionId, row.Request, row.HeldUntil, _logger);
            if (request.IsFailure || request.Value is null)
            {
                await CloseUnreadable(tracker, gateway, store, row.ExecutionId, request.CurrentMessage, cancellationToken).ConfigureAwait(false);
            }
            else if (IsAtOnce(request.Value) && !Is(item, ExecutionStateTypes.AwaitingApproval))
            {
                // PipelineStoredRunStarter starts or ends at-once runs.
                continue;
            }
            else if (Is(item, ExecutionStateTypes.AwaitingApproval))
            {
                approvals.Add(request.Value);
            }
            else if (Is(item, ExecutionStateTypes.Scheduled))
            {
                waiting.Add(request.Value);
            }
            else if (!await EndsWithItsStop(services, tracker, gateway, store, item, cancellationToken).ConfigureAwait(false))
            {
                interrupted.Add(new InterruptedRun(request.Value, row.Restarts));
            }
        }

        return GenericResult<Unstarted>.Success(new Unstarted(waiting, approvals, interrupted));
    }

    // Ends a run that was told to stop before its host was lost (FDW-10521). A run whose stop cannot be read, or that cannot be ended, keeps its request for the next start.
    private async Task<bool> EndsWithItsStop(
        IServiceProvider services, IExecutionTracker tracker, IDataGateway gateway, string store, IExecutionItem run, CancellationToken cancellationToken)
    {
        var read = await PipelineRunStopRecord.Read(tracker, run.Id, _logger, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            PipelineRunRecoveryLog.StoppedRunLeft(_logger, run.Id, run.Name, read.CurrentMessage);
            return true;
        }

        if (read.Value is not { } stop)
        {
            return false;
        }

        PipelineRunRecoveryLog.StoppedRunEnds(_logger, run.Id, run.Name, stop.Outcome.Name, stop.Reason);
        await CloseMetrics(gateway, store, run.Id, OpenRunRecords.EndOf(run.State, stop.Outcome.ClosesIn), stop.Reason, cancellationToken).ConfigureAwait(false);
        var closed = await Records(services, store).Close(run.Id, stop.Outcome.ClosesIn, stop.Outcome.Name, stop.Reason, cancellationToken).ConfigureAwait(false);
        if (closed.IsFailure)
        {
            PipelineRunRecoveryLog.StoppedRunLeft(_logger, run.Id, run.Name, closed.CurrentMessage);
            return true;
        }

        _ = await Remove(gateway, store, run.Id, cancellationToken).ConfigureAwait(false);
        return true;
    }

    // The metrics row of an ended run that was left open (FDW-10509).
    private async Task EndOpenMetrics(IDataGateway gateway, string store, IExecutionItem run, CancellationToken cancellationToken)
    {
        var updated = await gateway.Execute<int>(
            Update.In<ExecutionUpdateRecord>(MetricsContainerName).DataStore(store).Path(PathName)
                .Where("Id", run.Id).Where("CompletedAt", FilterOperators.ByName("IsNull"), null)
                .Value(new ExecutionUpdateRecord { Status = run.State.IsSuccess ? "Succeeded" : run.State.Name, CompletedAt = run.CompletedAt, ErrorMessage = run.ResultMessage }),
            cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            PipelineRunRecoveryLog.MetricsNotWritten(_logger, run.Id, updated.CurrentMessage);
        }
    }

    // A stored request is kept for a run that has not started (Scheduled, AwaitingApproval) and for one that was running when the host stopped (Running, or
    // on its way there, Triggered or Initialized, FDW-3236), and for one the host stopped itself, which it marked Interrupted and left its request so the next start
    // applies the retry or leave rule (FDW-3786); a run in any other state has ended, and its request is stale.
    private static bool IsKept(IExecutionItem item) =>
        Is(item, ExecutionStateTypes.Scheduled) || Is(item, ExecutionStateTypes.AwaitingApproval)
        || Is(item, ExecutionStateTypes.Running) || Is(item, ExecutionStateTypes.Triggered) || Is(item, ExecutionStateTypes.Initialized)
        || Is(item, ExecutionStateTypes.Interrupted);

    private static bool IsCutOff(IExecutionItem item) =>
        IsKept(item) && !Is(item, ExecutionStateTypes.Scheduled) && !Is(item, ExecutionStateTypes.AwaitingApproval);

    // The parent was cut off with the host, or a stop had ended it before.
    private async Task<bool> EndsWithItsParent(IExecutionTracker tracker, IExecutionItem run, HashSet<Guid> cutOff, CancellationToken cancellationToken)
    {
        if (run.ParentId is not { } parentId || !OpenRunRecords.EndsWithParent(run))
        {
            return false;
        }

        if (cutOff.Contains(parentId))
        {
            return true;
        }

        var parent = await tracker.GetItem(parentId, cancellationToken).ConfigureAwait(false);
        if (parent.IsFailure || parent.Value is null)
        {
            PipelineRunRecoveryLog.RunRecordUnreadable(_logger, parentId, parent.CurrentMessage);
            return false;
        }

        return Is(parent.Value, ExecutionStateTypes.Cancelled) || Is(parent.Value, ExecutionStateTypes.TimedOut);
    }

    private async Task ForgetWithTheirParents(
        IDataGateway gateway, string store, IReadOnlyList<IExecutionItem> runs, Func<IExecutionItem, string, Task<IGenericResult>> close, CancellationToken cancellationToken)
    {
        foreach (var run in runs)
        {
            var state = OpenRunRecords.EndOf(run.State, ExecutionStateTypes.Interrupted);
            var reason = PipelineRunRecoveryLog.RunEndsWithItsParent(_logger, run.Id, run.Name).Message;
            await CloseMetrics(gateway, store, run.Id, state, reason, cancellationToken).ConfigureAwait(false);
            var closed = await close(run, reason).ConfigureAwait(false);
            if (closed.IsFailure)
            {
                // The request stays, so the next start tries again.
                PipelineRunRecoveryLog.RecordNotClosed(_logger, run.Id, closed.CurrentMessage);
                continue;
            }

            _ = await Remove(gateway, store, run.Id, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Checks whether a run is an at-once run.</summary>
    /// <param name="request">The run's stored request.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal static bool IsAtOnce(PipelineExecutionRequest request) => string.Equals(request.RunMode, PipelineRunModes.ByName("AtOnce").Name, StringComparison.Ordinal);

    private static bool Is(IExecutionItem item, IExecutionStateType state) => string.Equals(item.State.Name, state.Name, StringComparison.Ordinal);

    // A request that cannot be read closes its run's record as failed, naming why, and is removed, so it does not come up again at every start.
    private async Task CloseUnreadable(
        IExecutionTracker tracker, IDataGateway gateway, string store, Guid executionId, string? reason, CancellationToken cancellationToken)
    {
        var closed = await tracker.Complete(executionId, false, "RunRequestUnreadable", reason, cancellationToken).ConfigureAwait(false);
        if (closed.IsFailure)
        {
            PipelineRunRecoveryLog.RecordNotClosed(_logger, executionId, closed.CurrentMessage);
            return;
        }

        _ = await Remove(gateway, store, executionId, cancellationToken).ConfigureAwait(false);
    }

    // How many records of unstarted runs have no stored request: runs accepted before requests were kept. They are left as they are. A run's execution record names no host,
    // so this count is across every host's rows (FDW-4084): it is told apart from another host's queued run by the row's id, whichever host the row names.
    private static async Task<IGenericResult<int>> WithoutRow(IExecutionTracker tracker, HashSet<Guid> withRow, CancellationToken cancellationToken)
    {
        var without = 0;
        foreach (var state in new IExecutionStateType[] { ExecutionStateTypes.Scheduled, ExecutionStateTypes.AwaitingApproval })
        {
            for (var page = 1; ; page++)
            {
                var listed = await tracker.ListExecutions(page, PageSize, ExecutionItemTypes.Job, state, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (listed.IsFailure || listed.Value is null)
                {
                    return listed.ToNewResult<int>();
                }

                without += listed.Value.Items.Count(item => !withRow.Contains(item.Id));
                if (listed.Value.Items.Count < PageSize)
                {
                    break;
                }
            }
        }

        return GenericResult<int>.Success(without);
    }

    // The run's bookkeeping context, as the background service establishes it: the run's tenant rides on it so the row lands under the run's tenant.
    private static void Elevate(IServiceProvider services, Guid? tenantId)
    {
        // Why required (FDW-4395): every host that runs the pipeline types registers the accessor, so an absent one is a host that is built wrong, and
        // the bookkeeping row would be written under no tenant context. It is a missing registration to be seen, not a case to step over.
        var accessor = services.GetRequiredService<IAuthenticationContextAccessor>();
        if (accessor.Current is not null)
        {
            return;
        }

        accessor.Current = tenantId is { } tenant ? new SystemAuthenticationContext(tenant) : new SystemAuthenticationContext();
    }
}
