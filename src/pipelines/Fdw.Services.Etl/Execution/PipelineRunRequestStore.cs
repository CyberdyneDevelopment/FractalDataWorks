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
    private readonly ILogger<PipelineRunRequestStore> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Record(PipelineExecutionRequest request, CancellationToken cancellationToken = default)
    {
        if (request.TenantId is not { } tenantId)
        {
            return Failure.From(PipelineRunRecoveryLog<PipelineRunRequestStore>.RunHasNoTenant(_logger, request.ExecutionId, request.PipelineName));
        }

        var text = PipelineRunRequestJson.Write(request, _logger);
        if (!text.HasSucceeded(out var textValue) || textValue is null)
        {
            return text.PassUp();
        }

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, tenantId);
            var open = Open(scope.ServiceProvider);
            if (!open.HasSucceeded(out var openValue))
            {
                return open.PassUp();
            }

            var host = await PipelineRunHost.IdOf(scope.ServiceProvider, _logger, cancellationToken).ConfigureAwait(false);
            return !host.HasSucceeded(out var hostValue)
                ? host.PassUp()
                : await Save(openValue.Gateway, openValue.Store, new Stamp(request.ExecutionId, tenantId, request.PersonId, hostValue, request.HeldUntil), textValue, 0, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RecordHeld(PipelineExecutionRequest request, DateTimeOffset heldUntil, CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, request.TenantId);
            var open = Open(scope.ServiceProvider);
            if (!open.HasSucceeded(out var openValue))
            {
                return open.PassUp();
            }

            var held = await openValue.Gateway.Execute<int>(
                Update.In<EtlPipelineRunRequestHold>(ContainerName).DataStore(openValue.Store).Path(PathName)
                    .Where("ExecutionId", request.ExecutionId)
                    .Value(new EtlPipelineRunRequestHold { HeldUntil = heldUntil }),
                cancellationToken).ConfigureAwait(false);
            if (held.IsCancelled)
            {
                return held.WithoutValue();
            }

            if (!held.HasSucceeded(out var heldValue))
            {
                return held.Caused(PipelineRunRecoveryLog<PipelineRunRequestStore>.RequestNotWritten(_logger, request.ExecutionId, held.CurrentMessage)).PassUp();
            }

            return heldValue > 0
                ? Result.Succeeded()
                : Failure.From(PipelineRunRecoveryLog<PipelineRunRequestStore>.RequestNotWritten(_logger, request.ExecutionId, "the run has no stored request"));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Forget(Guid executionId, CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, null);
            var open = Open(scope.ServiceProvider);
            return !open.HasSucceeded(out var openValue) ? open.PassUp() : await Remove(openValue.Gateway, openValue.Store, executionId, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineExecutionRequest>> StartAgain(InterruptedRun run, CancellationToken cancellationToken = default)
    {
        var old = run.Request;

        // A stored request with the empty tenant is a run with no tenant (FDW-7989): it is not started again, and no tenant is guessed for it.
        if (old.TenantId is not { } tenantId || tenantId == Guid.Empty)
        {
            return Failure.From(PipelineRunRecoveryLog<PipelineRunRequestStore>.RunHasNoTenant(_logger, old.ExecutionId, old.PipelineName));
        }

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, tenantId);
            var open = Open(scope.ServiceProvider);
            if (!open.HasSucceeded(out var openValue))
            {
                return open.PassUp<PipelineExecutionRequest>();
            }

            var restart = await PrepareRestart(scope.ServiceProvider, openValue.Store, run, tenantId, cancellationToken).ConfigureAwait(false);
            return !restart.HasSucceeded(out var prepared) || prepared is null
                ? restart.PassUp<PipelineExecutionRequest>()
                : await Replace(scope.ServiceProvider.GetRequiredService<IExecutionItemTransactions>(), prepared, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<CommittedLoad>>> CommittedLoads(InterruptedRun run, CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, run.Request.TenantId);
            var tracking = await RunTrackingReader.Read(scope.ServiceProvider.GetRequiredService<IExecutionTracker>(), run.Request.ExecutionId, cancellationToken).ConfigureAwait(false);
            if (tracking.IsCancelled)
            {
                return tracking.PassUp<IReadOnlyList<CommittedLoad>>();
            }

            if (!tracking.HasSucceeded(out var trackingValue) || trackingValue is null)
            {
                return tracking.Caused(PipelineRunRecoveryLog<PipelineRunRequestStore>.CommittedLoadsNotRead(_logger, run.Request.ExecutionId, tracking.CurrentMessage)).PassUp<IReadOnlyList<CommittedLoad>>();
            }

            // Why a flag the records do not state counts as not repeating: a retry over a load that may add its rows again is refused, and the refusal says so.
            var loads = new List<CommittedLoad>();
            foreach (var component in trackingValue.Stages.SelectMany(stage => stage.Components))
            {
                if (component.RowsCommitted is { } rows && rows > 0)
                {
                    loads.Add(new CommittedLoad(component.Name, rows, component.RepeatsToSameResult == true));
                }
            }

            return Result<IReadOnlyList<CommittedLoad>>.Succeeded(loads);
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> GiveUp(InterruptedRun run, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Failure.From(PipelineRunRecoveryLog<PipelineRunRequestStore>.GiveUpReasonRequired(_logger));

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, run.Request.TenantId);
            var open = Open(scope.ServiceProvider);
            if (!open.HasSucceeded(out var openValue))
            {
                return open.PassUp();
            }

            await CloseMetrics(openValue.Gateway, openValue.Store, run.Request.ExecutionId, ExecutionStateTypes.Interrupted, reason, cancellationToken).ConfigureAwait(false);
            var closed = await Records(scope.ServiceProvider, openValue.Store)
                .Close(run.Request.ExecutionId, ExecutionStateTypes.Interrupted, "ServerStopped", reason, cancellationToken).ConfigureAwait(false);
            if (closed.IsCancelled)
            {
                return closed;
            }

            return closed.IsFailure
                ? closed.Caused(PipelineRunRecoveryLog<PipelineRunRequestStore>.RecordNotClosed(_logger, run.Request.ExecutionId, closed.CurrentMessage))
                : await Remove(openValue.Gateway, openValue.Store, run.Request.ExecutionId, cancellationToken).ConfigureAwait(false);
        }
    }

    private OpenRunRecords Records(IServiceProvider services, string store) => OpenRunRecords.Of(services, store, _logger);

    // The metrics row ends in the state its execution record ends in, with the reason (FDW-3787).
    private async Task CloseMetrics(IDataGateway gateway, string store, Guid executionId, IExecutionStateType state, string reason, CancellationToken cancellationToken)
    {
        var updated = await gateway.Execute<int>(MetricsEnd(store, executionId, state, DateTimeOffset.UtcNow, reason), cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            // The metrics row is the second record of the run; the run is closed all the same.
            updated.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRunRequestStore>.MetricsNotWritten(_logger, executionId, reason.Message));
        }
    }

    private static DataGatewayCall MetricsEnd(string store, Guid executionId, IExecutionStateType state, DateTimeOffset endedAt, string reason) =>
        Update.In<ExecutionUpdateRecord>(MetricsContainerName).DataStore(store).Path(PathName).Where("Id", executionId)
            .Value(new ExecutionUpdateRecord { Status = state.Name, CompletedAt = endedAt, ErrorMessage = reason });

    // Every read of a restart, before its transaction opens.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Restart>> PrepareRestart(IServiceProvider services, string store, InterruptedRun run, Guid tenantId, CancellationToken cancellationToken)
    {
        var old = run.Request;
        var host = await PipelineRunHost.IdOf(services, _logger, cancellationToken).ConfigureAwait(false);
        if (!host.HasSucceeded(out var hostValue))
        {
            return host.PassUp<Restart>();
        }

        // The restarted run is a run of the Queued mode (this store keeps the Queued mode's requests); its row states where it came from like any other (FDW-6519).
        var origin = services.GetRequiredService<IPipelineRunOrigins>().Of(old.PersonId, PipelineRunModes.ByName("Queued").Name);
        if (!origin.HasSucceeded(out var originValue) || originValue is not { } stated)
        {
            return origin.PassUp<Restart>();
        }

        var again = Again(old);
        var text = PipelineRunRequestJson.Write(again, _logger);
        if (!text.HasSucceeded(out var kept) || kept is null)
        {
            return text.PassUp<Restart>();
        }

        var open = await Records(services, store).Hold(old.ExecutionId, cancellationToken).ConfigureAwait(false);
        if (open.IsCancelled)
        {
            return open.PassUp<Restart>();
        }

        if (!open.HasSucceeded(out var records) || records is null)
        {
            return open.Caused(PipelineRunRecoveryLog<PipelineRunRequestStore>.StartAgainFailed(_logger, old.ExecutionId, open.CurrentMessage)).PassUp<Restart>();
        }

        return Result<Restart>.Succeeded(new Restart(
            store,
            old.ExecutionId,
            again,
            new EtlPipelineExecutionRecord
            {
                Id = again.ExecutionId, PipelineName = again.PipelineName, TenantId = tenantId, ScheduleName = again.ScheduleName, Status = ExecutionStateTypes.Scheduled.Name,
                ActingPersonId = stated.ActingPersonId, RunMode = stated.RunMode, ExecutingHost = stated.ExecutingHost, ExecutingSlot = stated.ExecutingSlot,
            },
            new EtlPipelineRunRequestRecord { ExecutionId = again.ExecutionId, TenantId = tenantId, PersonId = again.PersonId, Request = kept, Restarts = run.Restarts + 1, HostId = hostValue },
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
        Content = old.Content,
        // Why what the old run was given: the restarted run is a new execution, and its record says what it was given as the first one's did (FDW-9639).
        GivenParameters = old.GivenParameters,
        // Why the first run of the chain, not the run just cut off: a run that is itself a restart carries the chain's first run, so the claims of every step are found in one place (FDW-6139).
        ContinuesRun = old.ContinuesRun is { } first ? first : old.ExecutionId,
        StartsOnLiveCopy = old.StartsOnLiveCopy,
        IsStored = true,
    };

    // The old run ends and the new one is stored in one transaction (FDW-10398).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<PipelineExecutionRequest>> Replace(IExecutionItemTransactions items, Restart restart, CancellationToken cancellationToken)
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
        if (written.IsCancelled)
        {
            return written.PassUp<PipelineExecutionRequest>();
        }

        if (!written.IsSuccess)
        {
            return written.Caused(PipelineRunRecoveryLog<PipelineRunRequestStore>.StartAgainFailed(_logger, restart.OldRun, written.CurrentMessage)).PassUp<PipelineExecutionRequest>();
        }

        PipelineRunRecoveryLog<PipelineRunRequestStore>.OpenRecordsClosed(_logger, restart.OldRun, restart.Open.Count, ExecutionStateTypes.Interrupted.Name);
        return Result<PipelineExecutionRequest>.Succeeded(restart.Request);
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ReplaceRows(IDataGatewayTransaction unit, Restart restart, DataGatewayCall oldMetrics, CancellationToken cancellationToken)
    {
        var removed = await unit.Execute<int>(
            Delete.From(ContainerName).DataStore(restart.Store).Path(PathName).Where("ExecutionId", restart.OldRun).Build(), cancellationToken).ConfigureAwait(false);
        if (!removed.HasSucceeded(out var removedRows))
        {
            return removed.PassUp();
        }

        if (removedRows != 1)
        {
            return Failure.From(PipelineRunRecoveryLog<PipelineRunRequestStore>.RunAlreadyReplaced(_logger, restart.OldRun));
        }

        var metrics = await unit.Execute<int>(
            Insert.Into<EtlPipelineExecutionRecord>(MetricsContainerName).DataStore(restart.Store).Path(PathName).Value(restart.Metrics), cancellationToken).ConfigureAwait(false);
        if (!metrics.IsSuccess)
        {
            return metrics.PassUp();
        }

        var stored = await unit.Execute<int>(
            Insert.Into<EtlPipelineRunRequestRecord>(ContainerName).DataStore(restart.Store).Path(PathName).Value(restart.Stored), cancellationToken).ConfigureAwait(false);
        if (!stored.IsSuccess)
        {
            return stored.PassUp();
        }

        var ended = await unit.Execute<int>(oldMetrics, cancellationToken).ConfigureAwait(false);
        return ended.WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineRunRecovery>> Recover(CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, null);
            var open = Open(scope.ServiceProvider);
            if (!open.HasSucceeded(out var openValue))
            {
                return open.PassUp<PipelineRunRecovery>();
            }

            var host = await PipelineRunHost.IdOf(scope.ServiceProvider, _logger, cancellationToken).ConfigureAwait(false);
            if (!host.HasSucceeded(out var hostValue))
            {
                return host.PassUp<PipelineRunRecovery>();
            }

            var tracker = scope.ServiceProvider.GetRequiredService<IExecutionTracker>();
            var keys = await Keys(openValue.Gateway, openValue.Store, cancellationToken).ConfigureAwait(false);
            if (!keys.HasSucceeded(out var keysValue) || keysValue is null)
            {
                return keys.PassUp<PipelineRunRecovery>();
            }

            var unstamped = keysValue.Count(key => key.HostId is null);
            if (unstamped > 0)
            {
                PipelineRunRecoveryLog<PipelineRunRequestStore>.RequestsWithoutHost(_logger, unstamped);
            }

            var rows = await Rows(openValue.Gateway, openValue.Store, hostValue, cancellationToken).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
            {
                return rows.PassUp<PipelineRunRecovery>();
            }

            var own = await OfThisSlot(
                openValue.Gateway, openValue.Store, rowsValue, scope.ServiceProvider.GetRequiredService<ISlotRole>().SlotName, cancellationToken).ConfigureAwait(false);
            if (!own.HasSucceeded(out var ownValue) || ownValue is null)
            {
                return own.PassUp<PipelineRunRecovery>();
            }

            var unstarted = await Classify(scope.ServiceProvider, tracker, openValue.Gateway, openValue.Store, ownValue, cancellationToken).ConfigureAwait(false);
            if (!unstarted.HasSucceeded(out var unstartedValue) || unstartedValue is null)
            {
                return unstarted.PassUp<PipelineRunRecovery>();
            }

            var without = await WithoutRow(tracker, keysValue.Select(key => key.ExecutionId).ToHashSet(), cancellationToken).ConfigureAwait(false);
            return !without.HasSucceeded(out var withoutValue)
                ? without.PassUp<PipelineRunRecovery>()
                : Result<PipelineRunRecovery>.Succeeded(new PipelineRunRecovery(unstartedValue.Waiting, unstartedValue.Approvals, unstartedValue.Interrupted, withoutValue));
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
    [ReturnsResultCodes(62127)]
    private Result<(IDataGateway Gateway, string Store)> Open(IServiceProvider services)
    {
        var store = _pipelineRuns.OperationalConnection;
        return string.IsNullOrWhiteSpace(store)
            ? Failure.From(PipelineRunRecoveryLog<PipelineRunRequestStore>.StoreNotNamed(_logger))
            : Result<(IDataGateway Gateway, string Store)>.Succeeded((services.GetRequiredService<IDataGatewayProvider>().ByName(DataGatewayNames.HostServices), store));
    }

    // A run accepted a second time (one approved after it was held for approval) already has its row: the row's request is rewritten.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Save(
        IDataGateway gateway, string store, Stamp stamp, string text, int restarts, CancellationToken cancellationToken)
    {
        var executionId = stamp.ExecutionId;
        var inserted = await gateway.Execute<int>(
            Insert.Into<EtlPipelineRunRequestRecord>(ContainerName).DataStore(store).Path(PathName)
                .Value(new EtlPipelineRunRequestRecord { ExecutionId = executionId, TenantId = stamp.TenantId, PersonId = stamp.PersonId, Request = text, HeldUntil = stamp.HeldUntil, Restarts = restarts, HostId = stamp.HostId }),
            cancellationToken).ConfigureAwait(false);
        if (inserted.IsCancelled)
        {
            return inserted.WithoutValue();
        }

        if (inserted.HasSucceeded(out _))
        {
            return Result.Succeeded();
        }

        var rewritten = await gateway.Execute<int>(
            Update.In<EtlPipelineRunRequestText>(ContainerName).DataStore(store).Path(PathName)
                .Where("ExecutionId", executionId)
                .Value(new EtlPipelineRunRequestText { Request = text }),
            cancellationToken).ConfigureAwait(false);
        if (rewritten.IsCancelled)
        {
            return rewritten.WithoutValue();
        }

        if (!rewritten.HasSucceeded(out var rows))
        {
            return rewritten.Caused(PipelineRunRecoveryLog<PipelineRunRequestStore>.RequestNotWritten(_logger, executionId, rewritten.CurrentMessage)).PassUp();
        }

        // No row to rewrite: the insert that failed is why the request is not stored.
        return rows > 0
            ? Result.Succeeded()
            : inserted.Caused(PipelineRunRecoveryLog<PipelineRunRequestStore>.RequestNotWritten(_logger, executionId, inserted.CurrentMessage)).PassUp();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Remove(IDataGateway gateway, string store, Guid executionId, CancellationToken cancellationToken)
    {
        var removed = await gateway.Execute<int>(
            Delete.From(ContainerName).DataStore(store).Path(PathName).Where("ExecutionId", executionId).Build(), cancellationToken).ConfigureAwait(false);
        if (removed.IsCancelled)
        {
            return removed.WithoutValue();
        }

        return removed.HasSucceeded(out _)
            ? Result.Succeeded()
            : removed.Caused(PipelineRunRecoveryLog<PipelineRunRequestStore>.RequestNotRemoved(_logger, executionId, removed.CurrentMessage)).PassUp();
    }

    // Only the rows that name this host (FDW-4084): another host's queued and running runs are never read, so they are never started or cut off here.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyList<EtlPipelineRunRequestRecord>>> Rows(IDataGateway gateway, string store, Guid hostId, CancellationToken cancellationToken)
    {
        var read = await gateway.Execute<IEnumerable<EtlPipelineRunRequestRecord>>(
            Query.From<EtlPipelineRunRequestRecord>(store, PathName, ContainerName).Where("HostId", hostId).Build(), cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is null
            ? read.PassUp<IReadOnlyList<EtlPipelineRunRequestRecord>>()
            : Result<IReadOnlyList<EtlPipelineRunRequestRecord>>.Succeeded([.. readValue]);
    }

    // The rows of the runs this copy's slot accepted (FDW-8432). Both copies of an A/B slot app are one host by name, so the rows of a store the copies
    // share, or rows carried from the other slot's store after a swap, name the other copy's runs too, and taking them up would start again, or close as
    // interrupted, runs that copy is still running. A run's slot is the one its metrics row states (written as the run is accepted). A row whose run states
    // another slot, or none, is left as it is and logged: nothing guesses whose it is. A host that is not on a slot takes up every row of the host, as before.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<EtlPipelineRunRequestRecord>>> OfThisSlot(
        IDataGateway gateway, string store, IReadOnlyList<EtlPipelineRunRequestRecord> rows, string? slot, CancellationToken cancellationToken)
    {
        if (slot is null)
        {
            return Result<IReadOnlyList<EtlPipelineRunRequestRecord>>.Succeeded(rows);
        }

        var own = new List<EtlPipelineRunRequestRecord>();
        foreach (var row in rows)
        {
            var read = await gateway.Execute<IEnumerable<EtlPipelineExecutionRecord>>(
                Query.From<EtlPipelineExecutionRecord>(store, PathName, MetricsContainerName).Where("Id", row.ExecutionId).Build(), cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is null)
            {
                return read.PassUp<IReadOnlyList<EtlPipelineRunRequestRecord>>();
            }

            var accepted = readValue.Select(metrics => metrics.ExecutingSlot).SingleOrDefault();
            if (string.Equals(accepted, slot, StringComparison.Ordinal))
            {
                own.Add(row);
            }
            else if (accepted is null)
            {
                PipelineRunRecoveryLog<PipelineRunRequestStore>.RunWithoutSlotLeft(_logger, row.ExecutionId, slot);
            }
            else
            {
                PipelineRunRecoveryLog<PipelineRunRequestStore>.RunOfAnotherSlotLeft(_logger, row.ExecutionId, accepted, slot);
            }
        }

        return Result<IReadOnlyList<EtlPipelineRunRequestRecord>>.Succeeded(own);
    }

    // Which run each row is for and which host accepted it, across every host: only to count the rows that name no host and to tell another host's queued run from a run with no
    // request. Nothing is started, cut off or closed from it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyList<EtlPipelineRunRequestKey>>> Keys(IDataGateway gateway, string store, CancellationToken cancellationToken)
    {
        var read = await gateway.Execute<IEnumerable<EtlPipelineRunRequestKey>>(
            Query.From<EtlPipelineRunRequestKey>(store, PathName, ContainerName).Build(), cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is null
            ? read.PassUp<IReadOnlyList<EtlPipelineRunRequestKey>>()
            : Result<IReadOnlyList<EtlPipelineRunRequestKey>>.Succeeded([.. readValue]);
    }

    // Splits the stored requests by what their run is now. A run that is Scheduled is waiting, one that is AwaitingApproval waits for approval, oldest first
    // by when the run was made; any other run has moved on, so its request is stale and removed. A run whose record cannot be read keeps its request.
    [ReturnsResultCodes]
    private async Task<Result<Unstarted>> Classify(
        IServiceProvider services, IExecutionTracker tracker, IDataGateway gateway, string store, IReadOnlyList<EtlPipelineRunRequestRecord> rows, CancellationToken cancellationToken)
    {
        var found = new List<(EtlPipelineRunRequestRecord Row, IExecutionItem Item)>();
        foreach (var row in rows)
        {
            var item = await tracker.GetItem(row.ExecutionId, cancellationToken).ConfigureAwait(false);
            if (!item.HasSucceeded(out var itemValue) || itemValue is null)
            {
                // One run that cannot be read must not keep the others from starting; its request stays for the next start.
                item.PassUp().LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRunRequestStore>.RunRecordUnreadable(_logger, row.ExecutionId, reason.Message));
            }
            else if (IsKept(itemValue))
            {
                found.Add((row, itemValue));
            }
            else
            {
                PipelineRunRecoveryLog<PipelineRunRequestStore>.StaleRequestRemoved(_logger, row.ExecutionId, itemValue.State.Name);
                await EndOpenMetrics(gateway, store, itemValue, cancellationToken).ConfigureAwait(false);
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
                ? Task.FromResult(Result.Succeeded())
                : Records(services, store).Close(run.Id, ExecutionStateTypes.Interrupted, "ServerStopped", reason, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        return [.. ended.Select(run => run.Id)];
    }

    // Sorts the kept requests, oldest first, by what the next start does with them.
    [ReturnsResultCodes]
    private async Task<Result<Unstarted>> Sort(
        IServiceProvider services, IExecutionTracker tracker, IDataGateway gateway, string store, IReadOnlyList<(EtlPipelineRunRequestRecord Row, IExecutionItem Item)> kept,
        CancellationToken cancellationToken)
    {
        var waiting = new List<PipelineExecutionRequest>();
        var approvals = new List<PipelineExecutionRequest>();
        var interrupted = new List<InterruptedRun>();
        foreach (var (row, item) in kept.OrderBy(pair => pair.Item.CreatedAt))
        {
            var request = PipelineRunRequestJson.Read(row.ExecutionId, row.Request, row.HeldUntil, _logger);
            if (!request.HasSucceeded(out var requestValue) || requestValue is null)
            {
                await CloseUnreadable(tracker, gateway, store, row.ExecutionId, request.PassUp(), cancellationToken).ConfigureAwait(false);
            }
            else if (IsAtOnce(requestValue) && !Is(item, ExecutionStateTypes.AwaitingApproval))
            {
                // PipelineStoredRunStarter starts or ends at-once runs.
                continue;
            }
            else if (Is(item, ExecutionStateTypes.AwaitingApproval))
            {
                approvals.Add(requestValue);
            }
            else if (Is(item, ExecutionStateTypes.Scheduled))
            {
                waiting.Add(requestValue);
            }
            else if (!await EndsWithItsStop(services, tracker, gateway, store, item, cancellationToken).ConfigureAwait(false))
            {
                interrupted.Add(new InterruptedRun(requestValue, row.Restarts));
            }
        }

        return Result<Unstarted>.Succeeded(new Unstarted(waiting, approvals, interrupted));
    }

    // Ends a run that was told to stop before its host was lost (FDW-10521). A run whose stop cannot be read, or that cannot be ended, keeps its request for the next start.
    private async Task<bool> EndsWithItsStop(
        IServiceProvider services, IExecutionTracker tracker, IDataGateway gateway, string store, IExecutionItem run, CancellationToken cancellationToken)
    {
        var read = await PipelineRunStopRecord.Read(tracker, run.Id, _logger, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var stop))
        {
            // The request stays, so the next start tries again.
            read.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRunRequestStore>.StoppedRunLeft(_logger, run.Id, run.Name, reason.Message));
            return true;
        }

        if (stop is null)
        {
            return false;
        }

        PipelineRunRecoveryLog<PipelineRunRequestStore>.StoppedRunEnds(_logger, run.Id, run.Name, stop.Outcome.Name, stop.Reason);
        await CloseMetrics(gateway, store, run.Id, OpenRunRecords.EndOf(run.State, stop.Outcome.ClosesIn), stop.Reason, cancellationToken).ConfigureAwait(false);
        var closed = await Records(services, store).Close(run.Id, stop.Outcome.ClosesIn, stop.Outcome.Name, stop.Reason, cancellationToken).ConfigureAwait(false);
        if (!closed.IsSuccess)
        {
            // The request stays, so the next start tries again.
            closed.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRunRequestStore>.StoppedRunLeft(_logger, run.Id, run.Name, reason.Message));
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
            // The run has ended; its metrics row is its second record.
            updated.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRunRequestStore>.MetricsNotWritten(_logger, run.Id, reason.Message));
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
        if (!parent.HasSucceeded(out var parentValue) || parentValue is null)
        {
            // The run is judged without its parent, as a run that has none.
            parent.PassUp().LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRunRequestStore>.RunRecordUnreadable(_logger, parentId, reason.Message));
            return false;
        }

        return Is(parentValue, ExecutionStateTypes.Cancelled) || Is(parentValue, ExecutionStateTypes.TimedOut);
    }

    private async Task ForgetWithTheirParents(
        IDataGateway gateway, string store, IReadOnlyList<IExecutionItem> runs, Func<IExecutionItem, string, Task<Result>> close, CancellationToken cancellationToken)
    {
        foreach (var run in runs)
        {
            var state = OpenRunRecords.EndOf(run.State, ExecutionStateTypes.Interrupted);
            var reason = PipelineRunRecoveryLog<PipelineRunRequestStore>.RunEndsWithItsParent(_logger, run.Id, run.Name).Message;
            await CloseMetrics(gateway, store, run.Id, state, reason, cancellationToken).ConfigureAwait(false);
            var closed = await close(run, reason).ConfigureAwait(false);
            if (!closed.IsSuccess)
            {
                // The request stays, so the next start tries again.
                closed.LogAndEnd(notClosed => PipelineRunRecoveryLog<PipelineRunRequestStore>.RecordNotClosed(_logger, run.Id, notClosed.Message));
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
        IExecutionTracker tracker, IDataGateway gateway, string store, Guid executionId, Result unreadable, CancellationToken cancellationToken)
    {
        var closed = await tracker.Complete(executionId, false, "RunRequestUnreadable", FailureRecordText.Of(unreadable), cancellationToken).ConfigureAwait(false);
        if (closed.IsCancelled)
        {
            return;
        }

        if (closed.IsFailure)
        {
            // The request stays, so the next start tries again.
            closed.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRunRequestStore>.RecordNotClosed(_logger, executionId, reason.Message));
            return;
        }

        _ = await Remove(gateway, store, executionId, cancellationToken).ConfigureAwait(false);
    }

    // How many records of unstarted runs have no stored request: runs accepted before requests were kept. They are left as they are. A run's execution record names no host,
    // so this count is across every host's rows (FDW-4084): it is told apart from another host's queued run by the row's id, whichever host the row names.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<int>> WithoutRow(IExecutionTracker tracker, HashSet<Guid> withRow, CancellationToken cancellationToken)
    {
        var without = 0;
        foreach (var state in new IExecutionStateType[] { ExecutionStateTypes.Scheduled, ExecutionStateTypes.AwaitingApproval })
        {
            for (var page = 1; ; page++)
            {
                var listed = await tracker.ListExecutions(page, PageSize, ExecutionItemTypes.Job, state, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (!listed.HasSucceeded(out var listedValue) || listedValue is null)
                {
                    return listed.PassUp<int>();
                }

                without += listedValue.Items.Count(item => !withRow.Contains(item.Id));
                if (listedValue.Items.Count < PageSize)
                {
                    break;
                }
            }
        }

        return Result<int>.Succeeded(without);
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
