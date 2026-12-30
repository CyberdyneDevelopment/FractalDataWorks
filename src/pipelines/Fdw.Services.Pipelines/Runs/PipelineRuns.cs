using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Abstractions;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Runs;

/// <summary>
/// The pipeline layer's run contract (FDW-6131): reads the pipeline, takes its pipeline type from the implementation its domain row names, and hands the
/// run to the runner this host registered for that type's run mode.
/// </summary>
/// <remarks>
/// <para>
/// Dispatch is by the source-generated <see cref="PipelineTypes"/> and <see cref="PipelineRunModes"/> lookups and by each runner's own
/// <see cref="IPipelineRunner.RunMode"/>, never by a switch on names: an implementation from another package declares its <see cref="PipelineTypes"/>
/// option (FDW-6244), and the package that hosts its run mode registers the runner.
/// </para>
/// <para>
/// The runners are given by constructor, so nothing is pulled from the container. A run started with its completion kept is remembered with the runner
/// that started it, for <see cref="Await"/>.
/// </para>
/// </remarks>
public sealed class PipelineRuns : IPipelineRuns
{
    private const string LiveGroupPrefix = "execution:";

    private readonly IPipelineConfigurationProvider _pipelines;
    private readonly IReadOnlyList<IPipelineRunner> _runners;
    private readonly IExecutionRunControl _runControl;
    private readonly IExecutionTracker _tracker;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly IGrantedRunPerson? _grantedPerson;
    private readonly IPipelineClosures? _closures;
    private readonly ConcurrentDictionary<Guid, IPipelineRunner> _awaitable = new();
    private readonly ILogger<PipelineRuns> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRuns"/> class.</summary>
    /// <param name="pipelines">Reads the pipeline a start names.</param>
    /// <param name="runners">The runners this host carries runs out with, one per run mode.</param>
    /// <param name="runControl">Reaches a run this host holds, to stop it.</param>
    /// <param name="tracker">Reads a run's execution record, to say what state it is in.</param>
    /// <param name="authentication">The caller of a start, whose person the run acts as (FDW-6137).</param>
    /// <param name="logger">The logger.</param>
    /// <param name="grantedPerson">
    /// Judges the stored grant a start names (<see cref="PipelineStart.RunGrantId"/>); none in a host that registers no pipeline execution services, which refuses such a start.
    /// </param>
    /// <param name="closures">Reads the content a run that carries rights is started with; null in a host that runs no pipelines, and the executor then refuses such a run.</param>
    public PipelineRuns(
        IPipelineConfigurationProvider pipelines,
        IEnumerable<IPipelineRunner> runners,
        IExecutionRunControl runControl,
        IExecutionTracker tracker,
        IAuthenticationContextAccessor authentication,
        ILogger<PipelineRuns>? logger = null,
        IGrantedRunPerson? grantedPerson = null,
        IPipelineClosures? closures = null)
    {
        _pipelines = pipelines;
        _runners = [.. runners];
        _runControl = runControl;
        _tracker = tracker;
        _authentication = authentication;
        _grantedPerson = grantedPerson;
        _closures = closures;
        _logger = logger ?? NullLogger<PipelineRuns>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> Start(PipelineStart start, CancellationToken cancellationToken = default)
    {
        var found = await Find(start, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } pipeline)
            return found.PassUp<Guid>();

        // An abstract pipeline (FDW-8724) is refused here by name, by the check a host's trigger asks before it records a run. A type no option names is refused by the
        // runner's lookup below.
        if (AbstractPipelineStart.Refusal(pipeline, _logger) is { } abstractStart)
            return abstractStart.PassUp<Guid>();

        // Why here (FDW-11088): every start passes this place, so no caller of a pipeline that is off has to ask.
        if (DisabledPipelineStart.Refusal(pipeline, start.TestRowsPerSource, _logger) is { } turnedOff)
            return turnedOff.PassUp<Guid>();

        var runner = RunnerOf(pipeline, start.RequiredRunMode);
        if (!runner.HasSucceeded(out var runnerValue) || runnerValue is not { } chosen)
            return runner.PassUp<Guid>();

        var person = await PersonOf(start, pipeline, cancellationToken).ConfigureAwait(false);
        if (!person.HasSucceeded(out var personValue))
            return person.PassUp<Guid>();

        var required = PersonRequired(pipeline, personValue);
        if (!required.IsSuccess)
            return required.PassUp<Guid>();

        var stated = await Stated(start with { PersonId = personValue }, pipeline, cancellationToken).ConfigureAwait(false);
        if (!stated.HasSucceeded(out var statedValue) || statedValue is not { } carried)
            return stated.PassUp<Guid>();

        var started = await chosen.Start(carried, pipeline, cancellationToken).ConfigureAwait(false);
        if (started.HasSucceeded(out var startedValue) && start.AwaitCompletion)
            _awaitable[startedValue] = chosen;

        return started;
    }

    // Why here (FDW-11040): the content a run's rights are given for is the content as this start reads it. A released or restored run, and a run a run starts, keep the
    // list they already carry.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<PipelineStart>> Stated(PipelineStart start, IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken)
    {
        if (_closures is null || start.Content is not null || start.Opened is not null || (start.RunRoles.Count == 0 && start.PersonId is null))
            return Result<PipelineStart>.Succeeded(start);

        var closure = await _closures.Of(pipeline, cancellationToken).ConfigureAwait(false);
        return !closure.HasSucceeded(out var closureValue) || closureValue is not { } read
            ? closure.PassUp<PipelineStart>()
            : Result<PipelineStart>.Succeeded(start with { Content = read.Content });
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Await(Guid executionId, CancellationToken cancellationToken = default)
    {
        if (!_awaitable.TryRemove(executionId, out var runner))
            return Failure.From(PipelineRunsLog<PipelineRuns>.RunNotAwaitable(_logger, executionId));

        return await runner.Await(executionId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    public Result Stop(Guid executionId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        PipelineRunsLog<PipelineRuns>.RunStopAsked(_logger, executionId, reason);
        return _runControl.Cancel(executionId);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineRunFollow>> Follow(Guid executionId, CancellationToken cancellationToken = default)
    {
        var read = (await _tracker.GetItem(executionId, cancellationToken).ConfigureAwait(false)).NoValueWhenMissing();

        // A run that could not be read is not one that is not there (FDW-8038).
        if (!read.HasSucceeded(out var item))
            return read.PassUp<PipelineRunFollow>();

        return item is null
            ? Failure.From(PipelineRunsLog<PipelineRuns>.RunNotReadable(_logger, executionId, read.CurrentMessage))
            : Result<PipelineRunFollow>.Succeeded(new PipelineRunFollow(
                executionId, LiveGroupPrefix + executionId.ToString("D", CultureInfo.InvariantCulture), item.State.Name));
    }

    // By id or by name, never both and never neither: which of them the caller named is part of what it asked for.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IPipelineImplementationConfiguration>> Find(PipelineStart start, CancellationToken cancellationToken)
    {
        if (start.PipelineId is { } id)
        {
            return string.IsNullOrWhiteSpace(start.PipelineName)
                ? Found(await _pipelines.Get(id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false), id.ToString("D", CultureInfo.InvariantCulture))
                : Failure.From(PipelineRunsLog<PipelineRuns>.PipelineNotNamed(_logger, "both"));
        }

        return string.IsNullOrWhiteSpace(start.PipelineName)
            ? Failure.From(PipelineRunsLog<PipelineRuns>.PipelineNotNamed(_logger, "neither"))
            : Found(await _pipelines.Get(start.PipelineName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false), start.PipelineName);
    }

    // A failed read is passed up with its own code; only a pipeline that is not there answers PipelineNotFound (FDW-8952).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IPipelineImplementationConfiguration> Found(Result<IPipelineImplementationConfiguration> read, string label) =>
        read.WhenAbsent(() => Failure.From(PipelineRunsLog<PipelineRuns>.PipelineNotFound(_logger, label, null)));

    // The person the run acts as (FDW-6137). A start that releases a held run acts as the person who asked for it, kept by the server with the run's request,
    // never as the caller releasing it. A schedule's fire acts as the person its stored grant names, once the server judged the grant (FDW-6144). A start that names a
    // stored grant acts as the person the grant names, judged here. Any other start acts as its caller, and only its caller: a start that names a person (a start a run makes names its
    // run's) must name its caller, and a caller that is no person (the system, a run acting as no person, a machine client) starts a run that acts as none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid?>> PersonOf(PipelineStart start, IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken)
    {
        if (start.RunGrantId is { } grantId)
            return await GrantedPersonOf(start, pipeline, grantId, cancellationToken).ConfigureAwait(false);

        var released = start.Opened is { ReleasesHeldRun: true };
        var granted = start.Opened is { ActsAsGrantedPerson: true };
        var (person, source) = released
            ? (start.PersonId, "the person who asked for the held run")
            : granted
                ? (start.PersonId, "the person of the schedule's stored grant")
                : (RunPerson.Of(_authentication.Current), "its caller");
        if (!released && !granted && start.PersonId is { } named && named != person)
        {
            return Failure.From(PipelineRunsLog<PipelineRuns>.RunPersonMismatch(
                _logger, pipeline.Name, named, person is { } acting ? $"{source}, person '{acting}'" : $"{source}, no person"));
        }

        if (person is { } runAs)
            PipelineRunsLog<PipelineRuns>.RunActsAsPerson(_logger, pipeline.Name, runAs, source);

        return person is null ? Result<Guid?>.NoValue() : Result<Guid?>.Succeeded(person);
    }

    // The person of the stored grant a start names: the grant is the one source of the person, so a start that also releases a held run or carries a schedule's grant is
    // refused, and so is one whose caller, or whose named person, is another person than the grant's.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid?>> GrantedPersonOf(PipelineStart start, IPipelineImplementationConfiguration pipeline, Guid grantId, CancellationToken cancellationToken)
    {
        if (start.Opened is { ReleasesHeldRun: true } || start.Opened is { ActsAsGrantedPerson: true })
        {
            var other = start.Opened.ReleasesHeldRun ? "releases a held run" : "carries the grant of a schedule's fire";
            return Failure.From(PipelineRunsLog<PipelineRuns>.RunGrantNotAlone(_logger, pipeline.Name, grantId, other));
        }

        if (_grantedPerson is not { } judge)
            return Failure.From(PipelineRunsLog<PipelineRuns>.RunGrantCannotBeJudged(_logger, pipeline.Name, grantId));

        var judged = await judge.Judge(new GrantedRunStart(grantId, pipeline.Name, start.TenantId, start.RunRoles), cancellationToken).ConfigureAwait(false);
        if (!judged.HasSucceeded(out var judgedValue))
            return judged.PassUp<Guid?>();

        var person = judgedValue;
        var source = $"the person of the stored grant {grantId:D}, person '{person}'";
        if (RunPerson.Of(_authentication.Current) is { } caller && caller != person)
            return Failure.From(PipelineRunsLog<PipelineRuns>.RunPersonMismatch(_logger, pipeline.Name, caller, source));

        if (start.PersonId is { } named && named != person)
            return Failure.From(PipelineRunsLog<PipelineRuns>.RunPersonMismatch(_logger, pipeline.Name, named, source));

        PipelineRunsLog<PipelineRuns>.RunActsAsPerson(_logger, pipeline.Name, person, $"the person of the stored grant {grantId:D}");
        return Result<Guid?>.Succeeded(person);
    }

    // A type that runs for a person (FDW-6137) is not started by anything that acts as none. A type no option names was refused by the runner's lookup before this is read.
    [ReturnsResultCodes(20832)]
    private Result PersonRequired(IPipelineImplementationConfiguration pipeline, Guid? person)
    {
        var type = PipelineTypes.ByName(pipeline.Implementation);
        return person is null && !ReferenceEquals(type, PipelineTypes.NotFound) && type.RequiresPerson
            ? Failure.From(PipelineRunsLog<PipelineRuns>.RunPersonMissing(_logger, pipeline.Name, type.Name))
            : Result.Succeeded();
    }

    // The pipeline type is the PipelineTypes option the domain row's implementation names (FDW-6244); the type names its run mode; the runner is the one
    // registered for that mode.
    // A start that requires a run mode (FDW-6701: the start an at-once run makes) is carried out by the runner of that mode whatever the type says; one that requires none is
    // carried out by the runner of its type's mode.
    [ReturnsResultCodeRange(60830, 60832)]
    [ReturnsResultCodeRange(60851, 60852)]
    private Result<IPipelineRunner> RunnerOf(IPipelineImplementationConfiguration pipeline, string? requiredRunMode)
    {
        if (requiredRunMode is not null)
            return RunnerOfRequired(pipeline, requiredRunMode);

        var type = PipelineTypes.ByName(pipeline.Implementation);
        if (ReferenceEquals(type, PipelineTypes.NotFound))
            return Failure.From(PipelineRunsLog<PipelineRuns>.PipelineTypeUnknown(_logger, pipeline.Name, pipeline.Implementation));

        var mode = PipelineRunModes.ByName(type.RunModeName);
        if (ReferenceEquals(mode, PipelineRunModes.NotFound))
            return Failure.From(PipelineRunsLog<PipelineRuns>.PipelineTypeRunModeUnknown(_logger, pipeline.Name, type.Name, type.RunModeName));

        if (_runners.FirstOrDefault(runner => string.Equals(runner.RunMode.Name, mode.Name, StringComparison.Ordinal)) is not { } chosen)
            return Failure.From(PipelineRunsLog<PipelineRuns>.PipelineRunModeUnsupported(_logger, pipeline.Name, type.Name, mode.Name));

        PipelineRunsLog<PipelineRuns>.RunHandedToRunner(_logger, pipeline.Name, type.Name, mode.Name);
        return Result<IPipelineRunner>.Succeeded(chosen);
    }

    [ReturnsResultCodeRange(60851, 60852)]
    private Result<IPipelineRunner> RunnerOfRequired(IPipelineImplementationConfiguration pipeline, string requiredRunMode)
    {
        var mode = PipelineRunModes.ByName(requiredRunMode);
        if (ReferenceEquals(mode, PipelineRunModes.NotFound))
            return Failure.From(PipelineRunsLog<PipelineRuns>.RequiredRunModeUnknown(_logger, pipeline.Name, requiredRunMode));

        if (_runners.FirstOrDefault(runner => string.Equals(runner.RunMode.Name, mode.Name, StringComparison.Ordinal)) is not { } chosen)
            return Failure.From(PipelineRunsLog<PipelineRuns>.RequiredRunModeUnsupported(_logger, pipeline.Name, mode.Name));

        PipelineRunsLog<PipelineRuns>.RunHandedToRunner(_logger, pipeline.Name, pipeline.Implementation, mode.Name);
        return Result<IPipelineRunner>.Succeeded(chosen);
    }
}
