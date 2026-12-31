using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Extensions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Opens a pipeline run for a run mode's runner (FDW-6141): judges the start (no cycle, no approval to wait for, its typed parameters, the operational store, the
/// origin its row will state), opens its execution item and run row, records the parameters it was given, and closes the item as failed when a start is refused
/// after it was opened.
/// </summary>
/// <remarks>
/// The code both the Queued and the AtOnce runner use, so a run that waits for its turn and a run that starts at once are opened the same way; what differs is what
/// each does with the run afterwards. Moved out of <see cref="QueuedPipelineRunner"/> unchanged.
/// </remarks>
internal sealed class PipelineRunOpening
{
    private const string RunContainerName = "PipelineExecution";
    private const string RunPath = "etl";

    private readonly IExecutionTracker _tracker;
    private readonly IDataGatewayProvider _dataGateways;
    private readonly IPipelineRunOrigins _origins;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly IPipelineRunAcceptance? _acceptance;
    private readonly IExecutionCompletionSignaler? _signaler;
    private readonly string _runMode;
    private readonly ILogger<PipelineRunOpening> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunOpening"/> class.</summary>
    /// <param name="tracker">Creates and closes the execution item of the run.</param>
    /// <param name="dataGateways">Writes the run row.</param>
    /// <param name="origins">Makes what the run's row states about where it came from.</param>
    /// <param name="settings">The settings the length of a chain of runs is judged against (FDW-6135).</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store the run's row is kept in.</param>
    /// <param name="acceptance">Stores the runs; null for a runner built without one, whose runs are written in separate steps.</param>
    /// <param name="signaler">Keeps a run's completion for a caller that awaits it, or null when the host keeps none.</param>
    /// <param name="runMode">The name of the run mode of the runner that opens the runs.</param>
    /// <param name="logger">The logger.</param>
    internal PipelineRunOpening(
        IExecutionTracker tracker,
        IDataGatewayProvider dataGateways,
        IPipelineRunOrigins origins,
        IEffectiveSettingsProvider settings,
        IHostPipelineRuns pipelineRuns,
        IPipelineRunAcceptance? acceptance,
        IExecutionCompletionSignaler? signaler,
        string runMode,
        ILogger<PipelineRunOpening> logger)
    {
        _tracker = tracker;
        _dataGateways = dataGateways;
        _origins = origins;
        _settings = settings;
        _pipelineRuns = pipelineRuns;
        _acceptance = acceptance;
        _signaler = signaler;
        _runMode = runMode;
        _logger = logger;
    }

    // What the start needs before anything is written: a pipeline that is not among the runs above it and asks no approval, its typed parameters, a
    // host that can await and keep the row.
    // The codes, from the body (FDW-6065): the ancestor check (20802, 20816), approval (20817), the parameter values (20253, 20001-20002, 20201-20204),
    // a completion this host cannot keep (20807), no operational store (60805) and an origin the row cannot state (60842).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<PlannedPipelineRun>> Plan(PipelineStart start, IPipelineImplementationConfiguration pipeline, CancellationToken ct)
    {
        if (start.ParentExecutionId is { } parent)
        {
            var ancestors = await CheckAncestors(parent, pipeline.Name, pipeline.Id, ct).ConfigureAwait(false);
            if (!ancestors.HasSucceeded(out var ancestorsValue))
                return ancestors.PassUp<PlannedPipelineRun>();

            // Why the length of the chain is judged here (FDW-6135): every run started under another one is opened by this code, the queued runner's and the at-once runner's alike, and the walk
            // above already counts the pipeline runs the start sits under. The limit is a setting and none is assumed.
            var chain = await JudgeChain(start, pipeline.Name, ancestorsValue, ct).ConfigureAwait(false);
            if (!chain.IsSuccess)
                return chain.PassUp<PlannedPipelineRun>();
        }

        // Why a refusal: a pipeline that requires approval waits for a person, and a run started from inside another run (or by project orchestration)
        // has none to wait for. Starting it anyway would run it without the approval its author asked for (FDW-1937). A person's trigger holds the run
        // for approval itself and starts it, once approved, with the execution it opened.
        if (pipeline is IApprovalGatedPipelineConfiguration { RequireApprovalToRun: true })
            return Failure.From(PipelineRunStartLog<PipelineRunOpening>.PipelineRequiresApproval(_logger, pipeline.Name));

        var declared = (pipeline as IDeclaresRunParameters)?.DeclaredRunParameters;
        var values = PipelineRunParameterValues.Resolve(declared, start.Parameters, _logger);
        if (!values.HasSucceeded(out var valuesValue) || valuesValue is not { } resolved)
            return values.PassUp<PlannedPipelineRun>();

        if (start.AwaitCompletion && _signaler is null)
            return Failure.From(PipelineRunStartLog<PipelineRunOpening>.CompletionNotAwaitable(_logger, pipeline.Name));

        var store = _pipelineRuns.OperationalConnection;
        if (string.IsNullOrWhiteSpace(store))
            return Failure.From(PipelineRunStartLog<PipelineRunOpening>.OperationalStoreNotNamed(_logger, pipeline.Name));

        // A host that keeps rows in the store without carrying out runs takes up no queue and recovers no run, so a run started on it would be left open.
        if (!_pipelineRuns.HostsAtOnceRuns)
            return Failure.From(PipelineRunStartLog<PipelineRunOpening>.HostCarriesOutNoRuns(_logger, _pipelineRuns.HostName, pipeline.Name));

        // What the run's row will say about where the run came from, made before anything is written: a run whose row could not state it is refused (FDW-6519).
        var origin = _origins.Of(start.PersonId, _runMode);
        return !origin.HasSucceeded(out var originValue) || originValue is not { } stated
            ? origin.PassUp<PlannedPipelineRun>()
            : Result<PlannedPipelineRun>.Succeeded(new PlannedPipelineRun(pipeline, resolved, store, declared, stated));
    }

    // A pipeline that starts itself, or one of the pipelines that started it, would never end: each run would start the next.
    // The chain of execution items above the starter is read and a run of the same pipeline among them is a refusal.
    // A run's item names its pipeline by the name or the id it was triggered by, so both are compared.
    // The walk also counts the pipeline runs above the start (FDW-6135): an item that names a pipeline is a pipeline run, any other item above it (a project's node, say) is not part of the chain.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> CheckAncestors(Guid parentExecutionId, string pipelineName, Guid pipelineId, CancellationToken ct)
    {
        var idText = pipelineId.ToString("D", CultureInfo.InvariantCulture);
        var runs = 0;
        Guid? current = parentExecutionId;
        while (current is { } id)
        {
            var read = (await _tracker.GetItem(id, ct).ConfigureAwait(false)).NoValueWhenMissing();
            if (!read.HasSucceeded(out var ancestor))
            {
                return read.PassUp<int>();
            }

            if (ancestor is null)
            {
                return Failure.From(PipelineRunStartLog<PipelineRunOpening>.PipelineNotStartable(
                    _logger, pipelineName, $"the execution it would be started under could not be read: {read.CurrentMessage}"));
            }

            if (ancestor.Parameters.TryGetValue("PipelineName", out var ran))
            {
                runs++;
                if (string.Equals(ran as string, pipelineName, StringComparison.OrdinalIgnoreCase) || string.Equals(ran as string, idText, StringComparison.OrdinalIgnoreCase))
                {
                    return Failure.From(PipelineRunStartLog<PipelineRunOpening>.PipelineIsAncestor(_logger, pipelineName, id));
                }
            }

            current = ancestor.ParentId;
        }

        return Result<int>.Succeeded(runs);
    }

    // The run the start would open is the runs above it and itself: the most is the setting's, and a setting that is not set to a positive number refuses the start.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> JudgeChain(PipelineStart start, string pipelineName, int runsAbove, CancellationToken ct)
    {
        var read = await _settings.Read<int>(SettingDefinitions.MaxPipelineChainDepth, start.TenantId, null, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp();

        if (!stated.TryGetValue(out var maximum) || maximum <= 0)
            return Failure.From(PipelineRunStartLog<PipelineRunOpening>.PipelineChainLimitNotSet(_logger, pipelineName, SettingDefinitions.MaxPipelineChainDepth));

        return runsAbove + 1 > maximum
            ? Failure.From(PipelineRunStartLog<PipelineRunOpening>.PipelineChainLimitReached(_logger, pipelineName, runsAbove + 1, maximum))
            : Result.Succeeded();
    }

    /// <summary>Stores a run.</summary>
    /// <param name="start">The start.</param>
    /// <param name="planned">The planned run.</param>
    /// <param name="requestOf">Makes the request of the run's execution id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The accepted run, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<PipelineRunAccepted>> Open(
        PipelineStart start, PlannedPipelineRun planned, Func<Guid, PipelineExecutionRequest> requestOf, CancellationToken ct)
    {
        if (_acceptance is null)
        {
            var opened = await OpenInSteps(start, planned, ct).ConfigureAwait(false);
            return !opened.HasSucceeded(out var executionId)
                ? opened.PassUp<PipelineRunAccepted>()
                : Result<PipelineRunAccepted>.Succeeded(new PipelineRunAccepted(executionId, requestOf(executionId), null));
        }

        var name = planned.Pipeline.Name;
        var accepted = await _acceptance.Accept(
            new PipelineRunToAccept
            {
                Request = requestOf(Guid.CreateVersion7()),
                RunMode = _runMode,
                ItemName = ItemName(name),
                Facts = Facts(name),
                CorrelationId = start.ParentExecutionId?.ToString("N"),
                ParentExecutionId = start.ParentExecutionId,
                DueAt = start.DueAt,
                StaysOnThisCopy = true,
            },
            ct).ConfigureAwait(false);
        return accepted.IsFailure
            ? accepted.Caused(NotCreated(start, name, accepted.CurrentMessage))
            : accepted;
    }

    // The execution item (in the run's tenant; a child of the starter's, carrying its correlation, when a run started it; due when the start says it was due)
    // and the run row beside it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> OpenInSteps(PipelineStart start, PlannedPipelineRun planned, CancellationToken ct)
    {
        var name = planned.Pipeline.Name;
        var created = await _tracker.CreateItem(
            ExecutionItemTypes.Job,
            ItemName(name),
            start.TenantId,
            subjectId: planned.Pipeline.Id,
            dueAt: start.DueAt,
            parentId: start.ParentExecutionId,
            correlationId: start.ParentExecutionId?.ToString("N"),
            triggerSource: start.TriggerSource,
            parameters: Facts(name),
            cancellationToken: ct).ConfigureAwait(false);
        if (created.IsCancelled)
        {
            return created.PassUp<Guid>();
        }

        if (!created.HasSucceeded(out var createdValue) || createdValue is not { } item)
        {
            return created.Caused(NotCreated(start, name, created.CurrentMessage)).PassUp<Guid>();
        }

        var written = await WriteRunRow(planned.Store, item.Id, name, start.TenantId, item.State.Name, planned.Origin, ct).ConfigureAwait(false);
        if (written.IsSuccess)
        {
            return Result<Guid>.Succeeded(item.Id);
        }

        // Ended here: the run row that was not written is the answer, and the run is not started.
        (await TakeBack(item.Id, "RunRowNotWritten", FailureRecordText.Of(written)).ConfigureAwait(false))
            .LogAndEnd(reason => EtlLog<PipelineRunOpening>.CompletionRecordFailed(_logger, item.Id, reason.Message));
        return written.PassUp<Guid>();
    }

    private static string ItemName(string pipelineName) => $"{pipelineName}_{DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}";

    private static Dictionary<string, object?> Facts(string pipelineName) => new(StringComparer.Ordinal) { ["PipelineName"] = pipelineName };

    [ReturnsResultCodes(70803, 70831)]
    private IGenericMessage NotCreated(PipelineStart start, string pipelineName, string? reason) => start.ParentExecutionId is { } parent
        ? PipelineRunStartLog<PipelineRunOpening>.ExecutionNotCreated(_logger, pipelineName, parent, reason)
        : PipelineRunStartLog<PipelineRunOpening>.RootExecutionNotCreated(_logger, pipelineName, reason);

    // What the started run was given, for its record (FDW-1756, FDW-1992, FDW-9639): each declared parameter it was given, and a parameter that took its declared default as not
    // given; none when it was given no declared parameter. The run's own records writer writes it, ahead of its move to Running.
    internal static IReadOnlyDictionary<string, object?>? GivenParameters(PipelineStart start, PlannedPipelineRun planned)
        => RunParameterEntries.EventData(planned.Declared, planned.Values, PipelineRunParameterValues.Defaulted(planned.Declared, start.Parameters.Select(supplied => supplied.Key)));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> WriteRunRow(string store, Guid executionId, string pipelineName, Guid tenantId, string state, PipelineRunOrigin origin, CancellationToken ct)
    {
        var insert = Insert.Into<EtlPipelineExecutionRecord>(RunContainerName)
            .DataStore(store)
            .Path(RunPath)
            .Value(new EtlPipelineExecutionRecord
            {
                Id = executionId, PipelineName = pipelineName, TenantId = tenantId, Status = state,
                ActingPersonId = origin.ActingPersonId, RunMode = origin.RunMode, ExecutingHost = origin.ExecutingHost, ExecutingSlot = origin.ExecutingSlot,
            });
        var written = await _dataGateways.ByName(DataGatewayNames.HostServices).Execute<int>(insert, ct).ConfigureAwait(false);
        if (written.IsCancelled)
        {
            return written.WithoutValue();
        }

        return written.IsFailure
            ? written.Caused(PipelineRunStartLog<PipelineRunOpening>.RunRowNotWritten(_logger, pipelineName, executionId, written.CurrentMessage)).PassUp()
            : Result.Succeeded();
    }

    /// <summary>Takes back a run that was not started.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="code">The result code.</param>
    /// <param name="refusal">The refusal.</param>
    /// <returns>The refusal; the cancel when the taking back was cancelled; or success when the stored run could not be taken back and still starts.</returns>
    [ReturnsCodesOfArgument(nameof(refusal))]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [RunsToCompletion("The run is not started; a stop would leave its stored record open.")]
    internal async Task<Result> Refuse(Guid executionId, string code, Result refusal)
    {
        var closed = await TakeBack(executionId, code, FailureRecordText.Of(refusal)).ConfigureAwait(false);
        if (closed.IsSuccess)
            return refusal;

        // Ended here: a run with no stored request has nothing to take back and stays refused.
        if (_acceptance is null)
        {
            closed.LogAndEnd(reason => EtlLog<PipelineRunOpening>.CompletionRecordFailed(_logger, executionId, reason.Message));
            return refusal;
        }

        if (closed.IsCancelled)
            return closed;

        // Ended here: a stored run that could not be taken back still starts.
        closed.LogAndEnd(reason => EtlLog<PipelineRunOpening>.CompletionRecordFailed(_logger, executionId, reason.Message));
        return Result.Succeeded();
    }

    // Without the caller's token: the run is taken back however its start ended.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [RunsToCompletion("The run is not started; a stop would leave its stored record open.")]
    private async Task<Result> TakeBack(Guid executionId, string code, string? reason)
    {
        return _acceptance is null
            ? await _tracker.Complete(executionId, false, code, reason, CancellationToken.None).ConfigureAwait(false)
            : await _acceptance.Refuse(executionId, code, reason, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>The request the run's executor runs: what the caller stated about the run, with the time limit the runner settles on.</summary>
    /// <param name="start">What the caller stated.</param>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="executionId">The run's execution.</param>
    /// <param name="values">The resolved parameter values.</param>
    /// <param name="timeoutSeconds">The time limit of the run, or null for none.</param>
    /// <param name="maxSteps">The step limit of the run, or null for none.</param>
    /// <param name="givenParameters">What the run was given, for its record; null when it was given none or its caller keeps that record.</param>
    /// <param name="limits">The time and step limits object the run takes its steps from (FDW-6701), or null when the run builds them from the two values above.</param>
    /// <param name="heldUntil">The time a run started due later is held until, or null for a run that is due now.</param>
    /// <returns>The request.</returns>
    internal static PipelineExecutionRequest RequestOf(
        PipelineStart start, IPipelineImplementationConfiguration pipeline, Guid executionId, IReadOnlyDictionary<string, object?>? values, int? timeoutSeconds, int? maxSteps,
        IReadOnlyDictionary<string, object?>? givenParameters, PipelineRunTimeAndStepLimits? limits = null, DateTimeOffset? heldUntil = null) => new()
    {
        ExecutionId = executionId,
        PipelineId = pipeline.Id,
        PipelineName = pipeline.Name,
        TriggerSource = start.TriggerSource,
        RunRoles = start.RunRoles,
        TenantId = start.TenantId,
        Parameters = values,
        TestRowsPerSource = start.TestRowsPerSource,
        ScheduleName = start.ScheduleName,
        ScheduleId = start.ScheduleId,
        TimeoutSeconds = timeoutSeconds,
        MaxSteps = maxSteps,
        Limits = limits,
        PersonId = start.PersonId,
        Content = start.Content,
        GivenParameters = givenParameters,
        HeldUntil = heldUntil,
        IsStored = start.Opened is { IsStored: true },
        StartsOnLiveCopy = start.Opened is { StartsOnLiveCopy: true }
    };
}
