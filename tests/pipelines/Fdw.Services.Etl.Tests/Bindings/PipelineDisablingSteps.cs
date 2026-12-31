using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Evaluations.PipelineRuns;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of PipelineDisabling.feature (FDW-3864, FDW-9493): <see cref="PipelineDisabler"/> over pipeline configurations and a run record that keep what they were given.</summary>
[Binding]
internal sealed class PipelineDisablingSteps
{
    private static readonly Guid Run = new("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid PipelineId = Guid.NewGuid();
    private const string Reason = "consecutiveFailures >= 3";

    private readonly Mock<IPipelineDisableRecord> _record = new();
    private readonly Configurations _configurations = new();
    private bool _recordRefuses;
    private Result? _result;

    public PipelineDisablingSteps() =>
        _record.Setup(r => r.Write(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<PipelineRunOutcome>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _recordRefuses ? Failure.From(new GenericMessage("the event was refused")) : Fdw.Results.Result.Succeeded());

    private sealed class Configurations : IPipelineFailureConfigurations
    {
        public GraphPipelineConfiguration? Stored { get; set; }

        public bool Refuses { get; set; }

        public GraphPipelineConfiguration? Saved { get; private set; }

        public Task<Result<GraphPipelineConfiguration?>> Read(Guid pipelineId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<GraphPipelineConfiguration?>>(Stored is { } stored && stored.Id == pipelineId ? Result<GraphPipelineConfiguration?>.Succeeded(stored) : Result<GraphPipelineConfiguration?>.NoValue());

        public Task<Result> Disable(GraphPipelineConfiguration pipeline, CancellationToken cancellationToken = default)
        {
            pipeline.IsEnabled = false;
            Saved = pipeline;
            return Task.FromResult(Refuses ? Failure.From(new GenericMessage("the save was refused")) : Fdw.Results.Result.Succeeded());
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static Dictionary<string, object?> Counted(string minutesAgo) => new(StringComparer.Ordinal)
    {
        [PipelineRunEvaluator.Failures] = JsonSerializer.Serialize(
            minutesAgo.Split([",", " and "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(minutes => new PipelineRunOutcome(Guid.NewGuid(), Now.AddMinutes(-int.Parse(minutes, CultureInfo.InvariantCulture)), false, true, "Validation", "FDW-20000", null))
                .ToArray()),
    };

    private async Task Fire(string pipeline, Guid? run, IReadOnlyDictionary<string, object?> values) =>
        _result = await new PipelineDisabler(_configurations, _record.Object, new FixedTime(Now)).Disable(
            new PolicyFiring<IEvaluationSubject>(new PipelineRun(
                PipelineId, pipeline, Guid.NewGuid(), run, DateTimeOffset.UnixEpoch, "Failed", null, null, null, null, null, null, null, null, string.Empty), "Runs", 1, values, Reason),
            TestContext.Current.CancellationToken);

    private Result Result() => Assert.IsAssignableFrom<Result>(_result);

    [Given("the enabled pipeline {string}")]
    public void TheEnabledPipeline(string name) => _configurations.Stored = new GraphPipelineConfiguration { Id = PipelineId, Name = name, IsEnabled = true };

    [Given("the disabled pipeline {string}")]
    public void TheDisabledPipeline(string name) => _configurations.Stored = new GraphPipelineConfiguration { Id = PipelineId, Name = name, IsEnabled = false };

    [Given("the run's record refuses the write")]
    public void TheRecordRefuses() => _recordRefuses = true;

    [Given("the save of the pipeline is refused")]
    public void TheSaveIsRefused() => _configurations.Refuses = true;

    [When("a DisablePipeline policy fires on a run of {string} that counted failures {string} minutes ago")]
    public Task FiresOnARun(string pipeline, string minutesAgo) => Fire(pipeline, Run, Counted(minutesAgo));

    [When("a DisablePipeline policy fires on {string} with no run, counting failures {string} minutes ago")]
    public Task FiresWithNoRun(string pipeline, string minutesAgo) => Fire(pipeline, null, Counted(minutesAgo));

    [When("a DisablePipeline policy fires on a run of {string} that carries no counted failures")]
    public Task FiresWithNoFailures(string pipeline) => Fire(pipeline, Run, new Dictionary<string, object?>(StringComparer.Ordinal));

    [Then("the policy has acted")]
    public void ThePolicyHasActed() => Assert.True(Result().IsSuccess, Result().CurrentMessage);

    [Then("the policy has failed")]
    public void ThePolicyHasFailed() => Assert.True(Result().IsFailure);

    [Then("{string} is disabled, marked with the time and the run")]
    public void ThePipelineIsDisabled(string name)
    {
        var saved = Assert.IsType<GraphPipelineConfiguration>(_configurations.Saved);
        Assert.Equal((name, false, Now, Run), (saved.Name, saved.IsEnabled, saved.DisabledByFailureRuleAt, saved.DisabledByFailureRuleRunId));
    }

    [Then("the run's record states {string}, {int} failures and the reason {string}")]
    public void TheRecordStates(string name, int failures, string reason) =>
        _record.Verify(
            r => r.Write(Run, name, failures, reason, It.Is<IReadOnlyList<PipelineRunOutcome>>(counted => counted.Count == failures), It.IsAny<CancellationToken>()), Times.Once);

    [Then("nothing is saved and nothing is recorded on the run")]
    public void NothingIsSaved()
    {
        Assert.Null(_configurations.Saved);
        _record.VerifyNoOtherCalls();
    }
}
