using System;
using System.Collections.Generic;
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
using Fdw.Services.Etl.Logging;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>Stores and takes back pipeline runs in the operational store (FDW-10331).</summary>
/// <remarks>The run is written as the caller. The keys, the settings and the Host row are read as the system.</remarks>
internal sealed class PipelineRunAcceptance : IPipelineRunAcceptance
{
    private const string PathName = "etl";
    private const string KeyContainer = "PipelineTriggerKey";
    private const string RunContainer = "PipelineExecution";
    private const string RequestContainer = "PipelineRunRequest";

    private readonly IExecutionTracker _tracker;
    private readonly IExecutionItemTransactions _items;
    private readonly IDataGatewayProvider _gateways;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly IHostConfigurationProvider _hosts;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly IHostEnvironment _environment;
    private readonly IPipelineRunOrigins _origins;
    private readonly ISlotRole _role;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly PipelineRunsInHand _inHand;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunAcceptance"/> class.</summary>
    /// <param name="tracker">The execution tracker.</param>
    /// <param name="items">Writes the execution item.</param>
    /// <param name="gateways">The data gateways.</param>
    /// <param name="pipelineRuns">The host's pipeline run settings.</param>
    /// <param name="hosts">The host configurations.</param>
    /// <param name="accessor">The current authentication context.</param>
    /// <param name="environment">The host environment.</param>
    /// <param name="origins">The run origins.</param>
    /// <param name="role">The slot role.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="inHand">The runs in hand.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">The logger.</param>
    public PipelineRunAcceptance(
        IExecutionTracker tracker,
        IExecutionItemTransactions items,
        IDataGatewayProvider gateways,
        IHostPipelineRuns pipelineRuns,
        IHostConfigurationProvider hosts,
        IAuthenticationContextAccessor accessor,
        IHostEnvironment environment,
        IPipelineRunOrigins origins,
        ISlotRole role,
        IEffectiveSettingsProvider settings,
        PipelineRunsInHand inHand,
        TimeProvider time,
        ILogger<PipelineRunAcceptance>? logger = null)
    {
        _tracker = tracker;
        _items = items;
        _gateways = gateways;
        _pipelineRuns = pipelineRuns;
        _hosts = hosts;
        _accessor = accessor;
        _environment = environment;
        _origins = origins;
        _role = role;
        _settings = settings;
        _inHand = inHand;
        _time = time;
        _logger = logger ?? NullLogger<PipelineRunAcceptance>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<Guid?>> EarlierRun(PipelineFireKey key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key.Text))
            return GenericResult<Guid?>.Failure(PipelineTriggerKeyLog.TriggerKeyRequired(_logger, "look for"));

        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
            return GenericResult<Guid?>.Failure(PipelineTriggerKeyLog.StoreNotNamed(_logger));

        using var system = new SystemAuthenticationContextScope(_accessor);
        var kept = await _settings.Read<int>(SettingDefinitions.PipelineTriggerKeyRetentionSeconds, null, null, cancellationToken).ConfigureAwait(false);
        if (kept.IsFailure || kept.Value is not { } stated)
            return kept.ToNewResult<Guid?>();

        if (!stated.TryGetValue(out var retention) || retention <= 0)
            return GenericResult<Guid?>.Failure(PipelineTriggerKeyLog.RetentionNotSet(_logger, SettingDefinitions.PipelineTriggerKeyRetentionSeconds));

        var oldest = _time.GetUtcNow().AddSeconds(-retention);
        if (key.FireTime < oldest)
        {
            return GenericResult<Guid?>.Failure(
                PipelineTriggerKeyLog.KeyExpired(_logger, key.Text, key.FireTime, retention, SettingDefinitions.PipelineTriggerKeyRetentionSeconds));
        }

        var removed = await Gateway.Execute<int>(
            Delete.From(KeyContainer).DataStore(store).Path(PathName).Where("FireTime", FilterOperators.ByName("LessThan"), oldest).Build(), cancellationToken).ConfigureAwait(false);
        return removed.IsFailure
            ? GenericResult<Guid?>.Failure(PipelineTriggerKeyLog.KeyNotKept(_logger, key.Text, removed.CurrentMessage))
            : await RunOf(store, key, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<PipelineRunAccepted>> Accept(PipelineRunToAccept run, CancellationToken cancellationToken = default)
    {
        var prepared = await Prepare(run, cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailure || prepared.Value is not { } rows)
            return prepared.ToNewResult<PipelineRunAccepted>();

        var parent = await ParentOf(run, cancellationToken).ConfigureAwait(false);
        if (parent.IsFailure)
            return parent.ToNewResult<PipelineRunAccepted>();

        // Before the write, so a stored run is in hand before the start service can read it.
        var executionId = run.Request.ExecutionId;
        if (!run.WaitsForApproval)
            _inHand.Take(executionId);

        var accepted = false;
        try
        {
            var written = await _items.Write(ItemOf(run, parent.Value), (unit, token) => WriteRows(unit, rows, token), cancellationToken).ConfigureAwait(false);
            var answer = written.IsSuccess
                ? Accepted(rows.Request)
                : await NotWritten(run, rows, written, cancellationToken).ConfigureAwait(false);
            accepted = answer.IsSuccess && answer.Value is { Request: not null };
            return answer;
        }
        finally
        {
            if (!accepted)
                _inHand.LetGo(executionId);
        }
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Refuse(Guid executionId, string code, string? reason, CancellationToken cancellationToken = default)
    {
        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
            return GenericResult.Failure(PipelineRunRecoveryLog.StoreNotNamed(_logger));

        var held = await _tracker.Hold(executionId, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure || held.Value is not { } item)
            return GenericResult.Caused(held, PipelineRunRecoveryLog.RecordNotClosed(_logger, executionId, held.CurrentMessage));

        if (!string.Equals(item.Item.State.Name, ExecutionStateTypes.Scheduled.Name, StringComparison.Ordinal))
            return GenericResult.Failure(PipelineRunRecoveryLog.RunNotTakenBack(_logger, executionId, item.Item.State.Name));

        var ended = _time.GetUtcNow();
        var closed = await _items.Write(
            ExecutionItemWrite.Changing(item) with { End = new ExecutionItemEnd(ExecutionStateTypes.Failed, ended, code, reason) },
            (unit, token) => TakeBackRows(unit, store, executionId, new ExecutionUpdateRecord { Status = ExecutionStateTypes.Failed.Name, CompletedAt = ended, ErrorMessage = reason }, token),
            cancellationToken).ConfigureAwait(false);
        return closed.IsFailure
            ? GenericResult.Caused(closed, PipelineRunRecoveryLog.RecordNotClosed(_logger, executionId, closed.CurrentMessage))
            : GenericResult.Success();
    }

    private IDataGateway Gateway => _gateways.ByName(DataGatewayNames.Main);

    private IGenericResult<PipelineRunAccepted> Accepted(PipelineExecutionRequest request) =>
        GenericResult<PipelineRunAccepted>.Success(new PipelineRunAccepted(request.ExecutionId, request, () => _inHand.LetGo(request.ExecutionId)));

    private async Task<IGenericResult<RunRows>> Prepare(PipelineRunToAccept run, CancellationToken cancellationToken)
    {
        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
            return GenericResult<RunRows>.Failure(PipelineRunRecoveryLog.StoreNotNamed(_logger));

        // Without the start service an accepted run might never start.
        if (!_pipelineRuns.HostsAtOnceRuns)
            return GenericResult<RunRows>.Failure(PipelineRunStartLog.HostCarriesOutNoRuns(_logger, _pipelineRuns.HostName, run.Request.PipelineName));

        var origin = _origins.Of(run.Request.PersonId, run.RunMode);
        if (origin.IsFailure || origin.Value is not { } stated)
            return origin.ToNewResult<RunRows>();

        var request = run.Request.AsStored(run.RunMode, !run.StaysOnThisCopy && _role.BackgroundWorkMayRun() is { IsSuccess: true, Value: true });
        var text = PipelineRunRequestJson.Write(request, _logger);
        if (text.IsFailure || text.Value is not { } kept)
            return text.ToNewResult<RunRows>();

        using var system = new SystemAuthenticationContextScope(_accessor);
        var host = await PipelineRunHost.IdOf(_environment, _hosts, _logger, cancellationToken).ConfigureAwait(false);
        return host.IsFailure
            ? host.ToNewResult<RunRows>()
            : GenericResult<RunRows>.Success(new RunRows(store, request, kept, host.Value, stated, StartingState(run).Name, run.Key));
    }

    private async Task<IGenericResult<HeldExecutionItem?>> ParentOf(PipelineRunToAccept run, CancellationToken cancellationToken)
    {
        if (run.ParentExecutionId is not { } parentId)
            return GenericResult<HeldExecutionItem?>.Success(null);

        var held = await _tracker.Hold(parentId, cancellationToken).ConfigureAwait(false);
        return held.IsFailure ? held.ToNewResult<HeldExecutionItem?>() : GenericResult<HeldExecutionItem?>.Success(held.Value);
    }

    private static IExecutionStateType StartingState(PipelineRunToAccept run) => run.WaitsForApproval ? ExecutionStateTypes.AwaitingApproval : ExecutionStateTypes.Scheduled;

    private static ExecutionItemWrite ItemOf(PipelineRunToAccept run, HeldExecutionItem? parent) =>
        ExecutionItemWrite.Starting(
            new ExecutionItemStart(run.Request.ExecutionId, ExecutionItemTypes.Job, run.ItemName, StartingState(run))
            {
                TenantId = run.Request.TenantId,
                SubjectId = run.Request.PipelineId,
                DueAt = run.DueAt,
                CorrelationId = run.CorrelationId,
                TriggerSource = run.Request.TriggerSource,
                Parameters = run.Facts,
            },
            parent) with
        {
            Events = run.GivenParameters is { } given ? [new ExecutionEventEntry(RunParameterEntries.EventType, "Parameters the run was given", given, null)] : [],
        };

    // The key first: a second call for the same fire waits on this row.
    private async Task<IGenericResult> WriteRows(IDataGatewayTransaction unit, RunRows rows, CancellationToken cancellationToken)
    {
        if (rows.Request.TenantId is not { } tenantId)
            return GenericResult.Failure(PipelineRunRecoveryLog.RunHasNoTenant(_logger, rows.Request.ExecutionId, rows.Request.PipelineName));

        if (rows.Key is { } key)
        {
            var claimed = await unit.Execute<int>(
                Insert.Into<EtlPipelineTriggerKeyRecord>(KeyContainer).DataStore(rows.Store).Path(PathName)
                    .Value(new EtlPipelineTriggerKeyRecord { TenantId = key.TenantId, KeyText = key.Text, FireTime = key.FireTime, ExecutionId = rows.Request.ExecutionId }),
                cancellationToken).ConfigureAwait(false);
            if (claimed.IsFailure)
                return claimed;
        }

        var metrics = await unit.Execute<int>(
            Insert.Into<EtlPipelineExecutionRecord>(RunContainer).DataStore(rows.Store).Path(PathName)
                .Value(new EtlPipelineExecutionRecord
                {
                    Id = rows.Request.ExecutionId, PipelineName = rows.Request.PipelineName, TenantId = tenantId, ScheduleName = rows.Request.ScheduleName, Status = rows.State,
                    ActingPersonId = rows.Origin.ActingPersonId, RunMode = rows.Origin.RunMode, ExecutingHost = rows.Origin.ExecutingHost, ExecutingSlot = rows.Origin.ExecutingSlot,
                }),
            cancellationToken).ConfigureAwait(false);
        if (metrics.IsFailure)
            return metrics;

        return await unit.Execute<int>(
            Insert.Into<EtlPipelineRunRequestRecord>(RequestContainer).DataStore(rows.Store).Path(PathName)
                .Value(new EtlPipelineRunRequestRecord { ExecutionId = rows.Request.ExecutionId, TenantId = tenantId, Request = rows.Text, HeldUntil = rows.Request.HeldUntil, HostId = rows.HostId }),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IGenericResult> TakeBackRows(IDataGatewayTransaction unit, string store, Guid executionId, ExecutionUpdateRecord ended, CancellationToken cancellationToken)
    {
        var key = await unit.Execute<int>(
            Delete.From(KeyContainer).DataStore(store).Path(PathName).Where("ExecutionId", executionId).Build(), cancellationToken).ConfigureAwait(false);
        if (key.IsFailure)
            return key;

        var metrics = await unit.Execute<int>(
            Update.In<ExecutionUpdateRecord>(RunContainer).DataStore(store).Path(PathName).Where("Id", executionId).Value(ended), cancellationToken).ConfigureAwait(false);
        if (metrics.IsFailure)
            return metrics;

        return await unit.Execute<int>(
            Delete.From(RequestContainer).DataStore(store).Path(PathName).Where("ExecutionId", executionId).Build(), cancellationToken).ConfigureAwait(false);
    }

    // A commit whose answer was lost looks like a failure, so the key is read again.
    private async Task<IGenericResult<PipelineRunAccepted>> NotWritten(PipelineRunToAccept run, RunRows rows, IGenericResult written, CancellationToken cancellationToken)
    {
        if (run.Key is not { } key)
            return written.ToNewResult<PipelineRunAccepted>();

        using var system = new SystemAuthenticationContextScope(_accessor);
        var holder = await RunOf(rows.Store, key, cancellationToken).ConfigureAwait(false);
        if (holder.IsFailure)
            return holder.ToNewResult<PipelineRunAccepted>();

        if (holder.Value is not { } executionId)
            return written.ToNewResult<PipelineRunAccepted>();

        return executionId == rows.Request.ExecutionId
            ? Accepted(rows.Request)
            : GenericResult<PipelineRunAccepted>.Success(new PipelineRunAccepted(executionId, null, null));
    }

    private async Task<IGenericResult<Guid?>> RunOf(string store, PipelineFireKey key, CancellationToken cancellationToken)
    {
        var read = await Gateway.Execute<IEnumerable<EtlPipelineTriggerKeyRecord>>(
            Query.From<EtlPipelineTriggerKeyRecord>(store, PathName, KeyContainer).Where("TenantId", key.TenantId).Where("KeyText", key.Text).Build(), cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is null)
            return GenericResult<Guid?>.Failure(PipelineTriggerKeyLog.KeyNotKept(_logger, key.Text, read.CurrentMessage));

        if (read.Value.FirstOrDefault() is not { } row)
            return GenericResult<Guid?>.Success(null);

        return row.ExecutionId is { } executionId
            ? GenericResult<Guid?>.Success(executionId)
            : GenericResult<Guid?>.Failure(PipelineTriggerKeyLog.KeyInProgress(_logger, key.Text));
    }

    private sealed record RunRows(string Store, PipelineExecutionRequest Request, string Text, Guid HostId, PipelineRunOrigin Origin, string State, PipelineFireKey? Key);
}
